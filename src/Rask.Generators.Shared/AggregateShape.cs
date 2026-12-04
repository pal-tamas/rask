using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     The one definition of what the <c>Rask.Data</c> generators and analyzers treat as an entity, an aggregate and a
///     value object — so the registry that maps them, the generator that writes them and the analyzers that check
///     them never disagree.
/// </summary>
/// <remarks>
///     Symbol-based and stateless: safe to call from any output callback over any compilation.
/// </remarks>
internal static class AggregateShape
{
    /// <summary>How deep value objects nest inside an entity before the walk stops.</summary>
    public const int MaxValueObjectDepth = 4;

    /// <summary>
    ///     The tenant column. The framework's on every entity, whether the entity declares the property or leaves
    ///     it a shadow one: never on a form model, so a post cannot set it, and never on a read face.
    /// </summary>
    public const string TenantColumn = "TenantId";

    private const string RaskDataNamespace = "Rask.Data";
    private const string RaskValuesNamespace = "Rask.Values";
    private const string EntityBase = "Entity";
    private const string AggregateBase = "Aggregate";
    private const string BelongsTo = "IBelongsTo";
    private const string BelongsToTenantThrough = "IBelongsToTenantThrough";
    private const string SharedBy = "ISharedBy";

    /// <summary>
    ///     Walks the base chain to <c>Rask.Data.Entity&lt;TId&gt;</c>, handing back <c>TId</c>. Returns false for a type
    ///     that is not an entity at all.
    /// </summary>
    public static bool TryGetIdType(ITypeSymbol symbol, out ITypeSymbol? idType)
    {
        idType = null;

        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            // By name and namespace rather than by display string: the display string carries the type-parameter
            // name, which is not ours to depend on.
            if (current is { Name: EntityBase, TypeArguments.Length: 1 } && IsRaskDataType(current))
            {
                idType = current.TypeArguments[0];
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="symbol" /> derives from <c>Rask.Data.Entity&lt;TId&gt;</c> (an aggregate included).</summary>
    public static bool IsEntity(ITypeSymbol symbol) => TryGetIdType(symbol, out _);

    /// <summary>Whether <paramref name="symbol" /> derives from <c>Rask.Data.Aggregate&lt;TId&gt;</c>.</summary>
    public static bool IsAggregate(ITypeSymbol symbol)
    {
        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: AggregateBase, TypeArguments.Length: 1 } && IsRaskDataType(current))
            {
                return true;
            }
        }

        return false;
    }

    // Mirrors Rask.Data.TraitSet. A generator targets netstandard2.0 and never loads the runtime assembly, so the
    // values are restated here and pinned against the enum by a test.
    public const int Created = 1;
    public const int Updated = 2;
    public const int Versioned = 4;
    public const int CreateModel = 8;
    public const int UpdateModel = 16;
    public const int Deletable = 32;
    public const int SoftDelete = 64;
    public const int PerTenant = 128;
    public const int Broadcast = 256;
    public const int SoftRemoved = 512;

    /// <summary>
    ///     The traits <paramref name="symbol" /> says — <c>Aggregate&lt;Guid&gt;, IHasTimestamps, ISoftDeletes</c> — as
    ///     <c>Rask.Data.TraitSet</c> bits. None when it says none: a table carries only what it asks for.
    /// </summary>
    /// <remarks>
    ///     Read off every interface the class has, its bases' included. The app's user (<see cref="IsAccount" />) carries
    ///     timestamps, a version and a delete as well: the build generates them into it beside its credentials, in a
    ///     partial this generator cannot see. Read at compile time and carried out as an int, since an ISymbol must not
    ///     cross an incremental-generator step.
    /// </remarks>
    public static int TraitsOf(INamedTypeSymbol symbol)
    {
        var traits = 0;
        var aggregate = IsAggregate(symbol);

        foreach (var trait in Traits(symbol))
        {
            traits |= TraitOf(trait, aggregate);
        }

        // An account's IBelongsTo<Tenant> types its optional TenantId and refers to the tenant, and partitions nothing:
        // sign-in finds an account before it knows its tenant, and an administrator belongs to none. Rask.Auth maps it.
        return IsAccount(symbol) ? (traits | AccountTraits) & ~PerTenant : traits;
    }

    // What the generated account partial says: IHasTimestamps, IVersioned, IDeletable.
    private const int AccountTraits = Created | Updated | Versioned | Deletable;

    /// <summary>
    ///     Whether <paramref name="symbol" /> is the app's user signing in through Rask.Auth: a partial class that says
    ///     <c>Rask.Data.IUser</c> where Rask.Auth is referenced, so the build generates its credentials into it.
    /// </summary>
    public static bool IsAccount(INamedTypeSymbol symbol) => AccountOf(symbol) is not null;

    /// <summary>
    ///     Rask.Auth's <c>IAccount</c> — the credentials the build generates into the app's user — when
    ///     <paramref name="symbol" /> is that user (<see cref="IsAccount" />); otherwise null. A user that is not partial
    ///     gets none (RASK240), so it is not one here either.
    /// </summary>
    public static INamedTypeSymbol? AccountOf(INamedTypeSymbol symbol) =>
        IsPartialClass(symbol) ? WantedAccountOf(symbol) : null;

    /// <summary>Whether every declaration of <paramref name="symbol" /> in source says <c>partial</c>.</summary>
    public static bool IsPartialClass(INamedTypeSymbol symbol) =>
        symbol.DeclaringSyntaxReferences.Length > 0 &&
        symbol.DeclaringSyntaxReferences.All(static r =>
            r.GetSyntax() is Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax c &&
            c.Modifiers.Any(static m => m.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.PartialKeyword)));

    /// <summary>
    ///     Rask.Auth's <c>IAccount</c> when <paramref name="symbol" /> says <c>Rask.Data.IUser</c>, is keyed the way an
    ///     account is and Rask.Auth is referenced — partial or not; otherwise null.
    /// </summary>
    public static INamedTypeSymbol? WantedAccountOf(INamedTypeSymbol symbol)
    {
        if (!symbol.AllInterfaces.Any(static i => string.Equals(i.Name, "IUser", StringComparison.Ordinal) && IsRaskDataType(i)) || !IsAccountKeyed(symbol))
        {
            return null;
        }

        if (symbol.AllInterfaces.FirstOrDefault(static i =>
                string.Equals(i.Name, "IAccount", StringComparison.Ordinal) && string.Equals(i.ContainingNamespace?.ToDisplayString(), "Rask.Auth", StringComparison.Ordinal)) is { } said)
        {
            return said;
        }

        if (symbol.ContainingAssembly?.GetTypeByMetadataName(AccountInterface) is { } own)
        {
            return own;
        }

        if (symbol.ContainingModule is not { } module)
        {
            return null;
        }

        foreach (var assembly in module.ReferencedAssemblySymbols)
        {
            if (assembly.GetTypeByMetadataName(AccountInterface) is { } account)
            {
                return account;
            }
        }

        return null;
    }

    private const string AccountInterface = "Rask.Auth.IAccount";

    // Keyed the way Rask.Auth carries an account: a Guid, a string holding one, or a typed id over one. A user keyed by a
    // number is one the app keeps itself — Current.User reads it, and nothing signs it in.
    private static bool IsAccountKeyed(INamedTypeSymbol symbol)
    {
        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Aggregate", TypeArguments.Length: 1 } && IsRaskDataType(current))
            {
                var key = current.TypeArguments[0];
                return key.SpecialType == SpecialType.System_String ||
                       string.Equals(key.ToDisplayString(), "System.Guid", StringComparison.Ordinal) ||
                       TypedIdShape.Of(key) == TypedIdValue.Guid || TypedIdShape.OfReferenced(key) == TypedIdValue.Guid;
            }
        }

        return false;
    }

    /// <summary>
    ///     Rask.Auth's <c>AccountColumns</c> — the shape of the account columns generated into the app's user and shown on its
    ///     read face — when <paramref name="symbol" /> is the app's user (<see cref="IsAccount" />); otherwise null.
    /// </summary>
    public static INamedTypeSymbol? AccountColumnsOf(INamedTypeSymbol symbol) =>
        AccountOf(symbol)?.ContainingAssembly.GetTypeByMetadataName("Rask.Auth.AccountColumns");

    /// <summary>Whether <paramref name="symbol" /> says <paramref name="trait" />.</summary>
    public static bool Has(INamedTypeSymbol symbol, int trait) => (TraitsOf(symbol) & trait) == trait;

    /// <summary>
    ///     The key type of the tenant <c>IBelongsTo&lt;TTenant&gt;</c> names, fully qualified — <c>global::System.Int32</c>
    ///     — or null for a tenant kept as a <c>Guid</c> (a <c>Guid</c> or a <c>string</c> key), or none.
    /// </summary>
    /// <remarks>
    ///     With <paramref name="compilation" />, an implied id (<see cref="TypedIdShape.IsImplied" />) is named by the full
    ///     name TypedIdGenerator gives it rather than as written, so it binds from generated code in any namespace.
    /// </remarks>
    public static string? TenantKeyOf(INamedTypeSymbol symbol, Compilation? compilation = null)
    {
        if (TenantKeyTypeOf(symbol) is not { } key)
        {
            return null;
        }

        var implied = compilation is null ? null : ImpliedTypedId.FqnOf(key, compilation);
        return implied ?? key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    /// <summary>
    ///     The key type of the tenant <c>IBelongsTo&lt;TTenant&gt;</c> names, or null for a tenant kept as a <c>Guid</c>
    ///     (a <c>Guid</c> or a <c>string</c> key), or none.
    /// </summary>
    public static ITypeSymbol? TenantKeyTypeOf(INamedTypeSymbol symbol)
    {
        if (TenantOf(symbol) is not { } tenant || !TryGetIdType(tenant, out var key) || key is null)
        {
            return null;
        }

        return key.SpecialType == SpecialType.System_String ||
               string.Equals(key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), "global::System.Guid", StringComparison.Ordinal)
            ? null
            : key;
    }

    /// <summary>The tenant aggregate <c>IBelongsTo&lt;TTenant&gt;</c> names, or null when the class names none.</summary>
    public static INamedTypeSymbol? TenantOf(INamedTypeSymbol symbol) => TypeArgumentOf(symbol, BelongsTo).FirstOrDefault();

    /// <summary>
    ///     The aggregate <c>IBelongsToTenantThrough&lt;TParent&gt;</c> names, fully qualified, or null when the class names
    ///     none.
    /// </summary>
    public static string? TenantParentOf(INamedTypeSymbol symbol) =>
        TenantParentTypeOf(symbol)?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    /// <summary>The aggregate <c>IBelongsToTenantThrough&lt;TParent&gt;</c> names, or null when the class names none.</summary>
    public static INamedTypeSymbol? TenantParentTypeOf(INamedTypeSymbol symbol) =>
        TypeArgumentOf(symbol, BelongsToTenantThrough).FirstOrDefault();

    /// <summary>
    ///     The tenant aggregate <c>ISharedBy&lt;TTenant&gt;</c> names, fully qualified, or null when the class names none or
    ///     is no aggregate: only a root is shared.
    /// </summary>
    public static string? SharedByOf(INamedTypeSymbol symbol) =>
        IsAggregate(symbol)
            ? SharedByTypeOf(symbol)?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
            : null;

    /// <summary>The tenant aggregate <c>ISharedBy&lt;TTenant&gt;</c> names, or null when the class names none.</summary>
    public static INamedTypeSymbol? SharedByTypeOf(INamedTypeSymbol symbol) =>
        TypeArgumentOf(symbol, SharedBy).FirstOrDefault();

    /// <summary>Whether a removed child keeps its row, stamped: it says <c>ISoftDeletes</c>.</summary>
    public static bool SoftRemoves(INamedTypeSymbol entity) => !IsAggregate(entity) && Has(entity, SoftRemoved);

    private static IEnumerable<INamedTypeSymbol> TypeArgumentOf(INamedTypeSymbol symbol, string trait) =>
        Traits(symbol)
            .Where(t => string.Equals(t.Name, trait, StringComparison.Ordinal) && t.TypeArguments.Length == 1)
            .Select(static t => t.TypeArguments[0])
            .OfType<INamedTypeSymbol>();

    /// <summary>Whether the table has <c>CreatedAt</c>: only when it says <c>IHasCreatedAt</c> or <c>IHasTimestamps</c>.</summary>
    public static bool StampsCreated(INamedTypeSymbol entity) => Has(entity, Created);

    /// <summary>Whether the table has <c>UpdatedAt</c>: only when it says <c>IHasUpdatedAt</c> or <c>IHasTimestamps</c>.</summary>
    public static bool StampsUpdated(INamedTypeSymbol entity) => Has(entity, Updated);

    /// <summary>Whether the aggregate has a <c>Version</c>: only when it says <c>IVersioned</c>.</summary>
    public static bool HasVersion(INamedTypeSymbol entity) => IsAggregate(entity) && Has(entity, Versioned);

    /// <summary>Whether the aggregate has a <c>DeletedAt</c>: only when it says <c>ISoftDeletes</c>.</summary>
    public static bool SoftDeletes(INamedTypeSymbol entity) => IsAggregate(entity) && Has(entity, SoftDelete);

    /// <summary>Whether the aggregate gets a generated <c>Delete</c>: <c>IDeletable</c> or <c>ISoftDeletes</c>.</summary>
    public static bool IsDeletable(INamedTypeSymbol entity) =>
        IsAggregate(entity) && (TraitsOf(entity) & (Deletable | SoftDelete)) != 0;

    /// <summary>Whether the aggregate gets a generated <c>Update</c> entry for its own <c>Update</c>: it says <c>IUpdatable</c>.</summary>
    public static bool IsUpdatable(INamedTypeSymbol entity) => IsAggregate(entity) && Says(entity, "IUpdatable");

    /// <summary>Whether the table is plumbing beside the domain — it says <c>IInfrastructure</c> — and so gets no operation entries.</summary>
    public static bool IsInfrastructure(INamedTypeSymbol entity) => Says(entity, "IInfrastructure");

    private static bool Says(INamedTypeSymbol entity, string marker) =>
        Traits(entity).Any(t => t.Arity == 0 && string.Equals(t.Name, marker, StringComparison.Ordinal));

    // Every Rask.Data interface the class has, its bases' and the groups' halves included.
    private static IEnumerable<INamedTypeSymbol> Traits(INamedTypeSymbol symbol) =>
        symbol.AllInterfaces.Where(IsRaskDataType);

    // ISoftDeletes means what its place makes it: a root's delete is a stamp, a child's removal keeps the row.
    private static int TraitOf(INamedTypeSymbol trait, bool aggregate)
    {
        if (!IsRaskDataType(trait))
        {
            return 0;
        }

        return trait.Name switch
        {
            "IHasCreatedAt" => Created,
            "IHasUpdatedAt" => Updated,
            "IVersioned" => Versioned,
            "IHasCreateForm" => CreateModel,
            "IHasUpdateForm" => UpdateModel,
            "IDeletable" => Deletable,
            "ISoftDeletes" => aggregate ? SoftDelete : SoftRemoved,
            BelongsTo or BelongsToTenantThrough => PerTenant,
            "IBroadcasts" => Broadcast,
            _ => 0,
        };
    }

    /// <summary>A type that becomes a table: concrete, non-static, non-generic, and an entity.</summary>
    public static bool IsMappedEntity(INamedTypeSymbol symbol) =>
        symbol is { IsAbstract: false, IsStatic: false, IsGenericType: false } && IsEntity(symbol);

    /// <summary>A type the generated writes are emitted for: a mapped entity that is an aggregate root.</summary>
    public static bool IsWritableAggregate(INamedTypeSymbol symbol) =>
        IsMappedEntity(symbol) && IsAggregate(symbol) && IsNameableFromGeneratedCode(symbol);

    /// <summary>
    ///     Whether a property of <paramref name="type" /> is a value object: a composite that is not an entity, not a
    ///     collection, and not a value EF Core maps as a column on its own.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         No marker is needed. What an aggregate holds is part of it: a record, a struct or a plain class that is
    ///         not itself an entity is stored as columns on the owner's row.
    ///     </para>
    ///     <para>
    ///         Types from the framework and the providers (<c>System.*</c>, <c>Microsoft.*</c>, NetTopologySuite,
    ///         Npgsql) are never value objects: EF Core and its providers map those themselves.
    ///     </para>
    /// </remarks>
    public static bool IsValueObjectType(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named ||
            named.SpecialType != SpecialType.None ||
            named.TypeKind is not (TypeKind.Class or TypeKind.Struct) ||
            named.IsAbstract ||
            named.IsGenericType ||
            named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ||
            IsEntity(named) ||
            IsCollection(named) ||
            IsFrameworkType(named))
        {
            return false;
        }

        return StoredProperties(named).Any();
    }

    /// <summary>
    ///     The value object a property of <paramref name="type" /> holds, or null when it holds none: the type
    ///     itself, or the one-value struct inside <c>T?</c> — optional, exactly as a nullable reference is.
    /// </summary>
    /// <remarks>
    ///     Only a struct that holds ONE value is unwrapped: it is a nullable column. A nullable struct of several
    ///     values is left as the plain value it has always been.
    /// </remarks>
    public static INamedTypeSymbol? ValueObjectTypeOf(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments.Length: 1 } optional)
        {
            return optional.TypeArguments[0] is INamedTypeSymbol held && IsValueObjectType(held) && HoldsOneValue(held) ? held : null;
        }

        return type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) is INamedTypeSymbol named && IsValueObjectType(named)
            ? named
            : null;
    }

    /// <summary>Whether a value object stores exactly one value that is not a value object itself.</summary>
    public static bool HoldsOneValue(INamedTypeSymbol valueObject)
    {
        var stored = StoredProperties(valueObject).Take(2).ToList();
        return stored.Count == 1 && ValueObjectTypeOf(stored[0].Type) is null;
    }

    /// <summary>
    ///     The properties of a value object that hold stored state: public getter, instance, and either a setter or a
    ///     backing field — a computed property (<c>Display =&gt; …</c>) is not one.
    /// </summary>
    /// <remarks>
    ///     A value object declared from a base that holds its value (<c>record DriverName(string Value) : Text(Value, MaxLength: 1000)</c>)
    ///     stores the base's <c>Value</c> and nothing else: the rules its base keeps are not state. One declared from
    ///     <c>Integer</c> (an <c>int</c> or a <c>long</c>) or <c>Value</c> stores its own positional members.
    /// </remarks>
    public static IEnumerable<IPropertySymbol> StoredProperties(INamedTypeSymbol type) =>
        DeclaredValueBaseOf(type) is "Text" or "Number" or "Day" or "Moment"
            ? HeldValue(type)
            : OwnStoredProperties(type);

    // The base's `Value`: Text's for a kind of text (Email, Password, …), the base's own for the others.
    private static List<IPropertySymbol> HeldValue(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            var held = current.GetMembers("Value").OfType<IPropertySymbol>().ToList();
            if (held.Count > 0)
            {
                return held;
            }
        }

        return [];
    }

    /// <summary>
    ///     The base record a one-value value object is declared from — <c>Text</c>, <c>Number</c>, <c>Integer</c>,
    ///     <c>Day</c> or <c>Moment</c> of Rask.Values, derived from directly, or <c>Value</c> for a record of ONE member
    ///     that is not a value object itself (<c>record Rank(int Value) : Value</c>) — or null for any other type.
    /// </summary>
    public static string? ValueBaseOf(INamedTypeSymbol type)
    {
        var valueBase = DeclaredValueBaseOf(type);
        return valueBase switch
        {
            "Text" or "Number" or "Integer" or "Day" or "Moment" => valueBase,
            "Value" when HoldsOneOwnValue(type) => valueBase,
            _ => null,
        };
    }

    // One positional member, and not a value object itself: `record Rank(int Value) : Value`.
    private static bool HoldsOneOwnValue(INamedTypeSymbol type)
    {
        var stored = OwnStoredProperties(type).Take(2).ToList();
        return stored.Count == 1 && ValueObjectTypeOf(stored[0].Type) is null;
    }

    private static IEnumerable<IPropertySymbol> OwnStoredProperties(INamedTypeSymbol type) =>
        type.GetMembers().OfType<IPropertySymbol>()
            .Where(static p => !p.IsStatic && !p.IsIndexer &&
                               p.DeclaredAccessibility == Accessibility.Public &&
                               p.GetMethod is { DeclaredAccessibility: Accessibility.Public } &&
                               (p.SetMethod is not null || HasBackingField(p)));

    /// <summary>
    ///     The Rask.Values base record a value object checked as it is made derives from directly — <c>Value</c>,
    ///     <c>Text</c>, <c>Number</c>, <c>Integer</c>, <c>Day</c>, <c>Moment</c>, <c>Range</c> or <c>FileValue</c> — or null
    ///     for any other type. A <c>FileValue</c> is a file on its way in, never a column: <see cref="ValueBaseOf" /> leaves it out.
    /// </summary>
    /// <remarks>
    ///     A record declared from one of the kinds of text — <c>Email</c>, <c>Phone</c>, <c>Url</c>, <c>Password</c>,
    ///     <c>Multiline</c> — is declared from <c>Text</c>: it holds a text, made and shaped as one (<see cref="TextKindOf" />
    ///     names the kind).
    /// </remarks>
    public static string? DeclaredValueBaseOf(INamedTypeSymbol type)
    {
        if (TextKindOf(type) is not null)
        {
            return "Text";
        }

        return type.BaseType is { Name: "Value" or "Text" or "Number" or "Integer" or "Day" or "Moment" or "Range" or "FileValue", Arity: 0, ContainingType: null } valueBase &&
               IsRaskValuesType(valueBase)
            ? valueBase.Name
            : null;
    }

    /// <summary>
    ///     The kind of text a value object is declared from — <c>Email</c>, <c>Phone</c>, <c>Url</c>, <c>Password</c> or
    ///     <c>Multiline</c> of Rask.Values, each a <c>Text</c> — or null for any other type, <c>Text</c> itself included.
    /// </summary>
    public static string? TextKindOf(INamedTypeSymbol type) =>
        type.BaseType is { Name: "Email" or "Phone" or "Url" or "Password" or "Multiline", Arity: 0, ContainingType: null } kind &&
        IsRaskValuesType(kind) &&
        kind.BaseType is { Name: "Text" } text && IsRaskValuesType(text)
            ? kind.Name
            : null;

    /// <summary>Whether <paramref name="type" /> is a value object declared from Rask.Values' <c>Password</c>: input only.</summary>
    public static bool IsPassword(ITypeSymbol type) =>
        type is INamedTypeSymbol named && string.Equals(TextKindOf(named), "Password", StringComparison.Ordinal);

    /// <summary>
    ///     The <c>T</c> of a <c>Rask.Values.Secret&lt;T&gt;</c>, or null for any other type: a value stored as its
    ///     ciphertext and never read back to a page.
    /// </summary>
    public static ITypeSymbol? SecretValueOf(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "Secret", Arity: 1, ContainingType: null } named &&
        string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Values", StringComparison.Ordinal)
            ? named.TypeArguments[0]
            : null;

    /// <summary>
    ///     Whether <paramref name="type" /> is stored but never shown: a <c>Rask.Values.Secret&lt;T&gt;</c>, or a
    ///     <c>Rask.Auth.PasswordHash</c> — a hash of a password a person chose, which an offline guess could still open.
    /// </summary>
    public static bool IsSecret(ITypeSymbol type) => SecretValueOf(type) is not null || IsAuthValue(type, PasswordHashName);

    /// <summary>
    ///     Whether <paramref name="type" /> is one of Rask.Auth's hashed values — <c>PasswordHash</c> or
    ///     <c>SecretToken</c> — each a column of the hash text through its own converter (<c>{Type}Converter</c>), and never
    ///     a form's field: it is made from what a person typed or was handed, never edited.
    /// </summary>
    public static bool IsHashedValue(ITypeSymbol type) => IsAuthValue(type, PasswordHashName) || IsAuthValue(type, SecretTokenName);

    private const string PasswordHashName = "PasswordHash";
    private const string SecretTokenName = "SecretToken";

    private static bool IsAuthValue(ITypeSymbol type, string name) =>
        type is INamedTypeSymbol { Arity: 0, ContainingType: null } named &&
        string.Equals(named.Name, name, StringComparison.Ordinal) &&
        string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Auth", StringComparison.Ordinal);

    /// <summary>
    ///     Whether <paramref name="type" /> is a <c>Secret&lt;T&gt;</c> or holds one — a member of a value object, however
    ///     deep — so whatever is read for a page leaves it out.
    /// </summary>
    public static bool HoldsSecret(ITypeSymbol type) => HoldsSecret(type, 0);

    private static bool HoldsSecret(ITypeSymbol type, int depth)
    {
        if (IsSecret(type))
        {
            return true;
        }

        return depth < MaxValueObjectDepth &&
               type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) is INamedTypeSymbol named &&
               IsValueObjectType(named) &&
               StoredProperties(named).Any(p => HoldsSecret(p.Type, depth + 1));
    }

    /// <summary>
    ///     Whether a value object declared from <c>Text</c> says an empty text is a value: <c>Text(Value, Required: false)</c>,
    ///     read from its base call as written (a constant <c>false</c>).
    /// </summary>
    public static bool AllowsEmptyText(INamedTypeSymbol type) =>
        DeclaredValueBaseOf(type) is "Text" &&
        type.DeclaringSyntaxReferences
            .Select(static r => r.GetSyntax())
            .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.RecordDeclarationSyntax>()
            .SelectMany(static d => d.BaseList?.Types.OfType<Microsoft.CodeAnalysis.CSharp.Syntax.PrimaryConstructorBaseTypeSyntax>() ?? [])
            .SelectMany(static call => call.ArgumentList.Arguments)
            .Any(static a => string.Equals(a.NameColon?.Name.Identifier.ValueText, "Required", StringComparison.Ordinal) &&
                             a.Expression.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.FalseLiteralExpression));

    /// <summary>Whether <paramref name="type" /> derives, at any depth, from Rask.Values' <c>Value</c>.</summary>
    public static bool IsValueRecord(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Value", Arity: 0, ContainingType: null } && IsRaskValuesType(current))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>How generated code writes <paramref name="property" />, or null when it cannot.</summary>
    public static WriteKind? WriteKindOf(IPropertySymbol property)
    {
        if (!IsNameableFromGeneratedCode(property.ContainingType))
        {
            return null;
        }

        if (property.SetMethod is { IsInitOnly: false } setter)
        {
            return setter.DeclaredAccessibility == Accessibility.Public ? WriteKind.Public : WriteKind.Setter;
        }

        return HasBackingField(property) ? WriteKind.Field : null;
    }

    /// <summary><c>Entity&lt;TId&gt;.Id</c> as <paramref name="entity" /> inherits it, or null when it is not an entity.</summary>
    public static IPropertySymbol? KeyProperty(INamedTypeSymbol entity)
    {
        for (var current = entity.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: EntityBase, TypeArguments.Length: 1 } && IsRaskDataType(current))
            {
                return current.GetMembers("Id").OfType<IPropertySymbol>().FirstOrDefault();
            }
        }

        return null;
    }

    /// <summary>Whether every type from <paramref name="type" /> outwards can be named from generated code.</summary>
    public static bool IsNameableFromGeneratedCode(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsRaskDataType(INamedTypeSymbol type) =>
        string.Equals(type.ContainingNamespace?.ToDisplayString(), RaskDataNamespace, StringComparison.Ordinal);

    private static bool IsRaskValuesType(INamedTypeSymbol type) =>
        string.Equals(type.ContainingNamespace?.ToDisplayString(), RaskValuesNamespace, StringComparison.Ordinal);

    private static bool HasBackingField(IPropertySymbol property)
    {
        var definition = property.OriginalDefinition;
        return definition.ContainingType.GetMembers().OfType<IFieldSymbol>()
            .Any(f => SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol, definition));
    }

    private static bool IsCollection(INamedTypeSymbol type) =>
        type.AllInterfaces.Any(static i => i.SpecialType == SpecialType.System_Collections_IEnumerable);

    private static bool IsFrameworkType(INamedTypeSymbol type)
    {
        var ns = type.ContainingNamespace?.ToDisplayString() ?? "";
        return string.Equals(ns, "System", StringComparison.Ordinal) || ns.StartsWith("System.", StringComparison.Ordinal) ||
               string.Equals(ns, "Microsoft", StringComparison.Ordinal) || ns.StartsWith("Microsoft.", StringComparison.Ordinal) ||
               ns.StartsWith("NetTopologySuite", StringComparison.Ordinal) ||
               ns.StartsWith("Npgsql", StringComparison.Ordinal);
    }
}
