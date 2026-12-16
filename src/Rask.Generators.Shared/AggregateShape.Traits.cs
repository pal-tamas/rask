using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

// The traits an aggregate says (Rask.Data.TraitSet), its tenant, and the app's user as Rask.Auth's account. Apart from
// AggregateShape.cs because only the Rask.Data generators read them: a generator that compiles the shape alone (Rask.Generators,
// for value objects and keys) carries none of it.
internal static partial class AggregateShape
{

    // Mirrors Rask.Data.TraitSet. A generator targets netstandard2.0 and never loads the runtime assembly, so the
    // values are restated here and pinned against the enum by a test.
    public const int Created = 1;
    public const int Updated = 2;
    public const int Versioned = 4;

    // 8, 16, 64, 256 and 512 were IHasCreateForm, IHasUpdateForm, ISoftDeletes and IBroadcasts: retired, and not given out
    // again.
    public const int Deletable = 32;
    public const int PerTenant = 128;

    // Not a TraitSet member: no marker says it, the ArchivedAt property does (ArchivedAtOf). Pinned against
    // Rask.Data's internal ConventionRegistry.Archivable by a test. Clear of every bit TraitSet names or has named.
    public const int Archivable = 1024;

    /// <summary>
    ///     The traits <paramref name="symbol" /> has — the stamps it declares (<c>public Moment CreatedAt { get; }</c>),
    ///     the <c>Version</c> every aggregate has, the tenant its <c>Tenant</c> names, and an
    ///     <c>ArchivedAt</c> it declares — as <c>Rask.Data.TraitSet</c> bits.
    /// </summary>
    /// <remarks>
    ///     Read off the class's properties and every interface it has, its bases' included. Rask's own plumbing tables have no
    ///     <c>Version</c> of the generator's: their configurations decide it. The app's user (<see cref="IsAccount" />) carries
    ///     timestamps and a delete as well: the build generates them into it beside its credentials, in a partial this
    ///     generator cannot see. Read at compile time and carried out as an int, since an ISymbol must not cross an
    ///     incremental-generator step.
    /// </remarks>
    public static int TraitsOf(INamedTypeSymbol symbol)
    {
        var traits = 0;
        var aggregate = IsAggregate(symbol);
        if (TenantOf(symbol) is not null)
        {
            traits |= PerTenant;
        }

        if (IsArchivable(symbol))
        {
            traits |= Archivable;
        }

        // Deletion is opted into by a member, not a trait: `public new void Delete() => base.Delete();`.
        if (aggregate && DeclaresDelete(symbol))
        {
            traits |= Deletable;
        }

        if (DeclaresStamp(symbol, CreatedAtName))
        {
            traits |= Created;
        }

        if (DeclaresStamp(symbol, UpdatedAtName))
        {
            traits |= Updated;
        }

        if (aggregate && !IsInfrastructure(symbol))
        {
            traits |= Versioned;
        }

        // An account's Tenant types its optional TenantId and refers to the tenant, and partitions nothing:
        // sign-in finds an account before it knows its tenant, and an administrator belongs to none. Rask.Auth maps it.
        return IsAccount(symbol) ? (traits | AccountTraits) & ~PerTenant : traits;
    }

    // What the generated account partial has: CreatedAt and UpdatedAt, a Version, and the public Delete() it declares.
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

    // Keyed the way Rask.Auth carries an account: a Guid, an int or a long, a string holding a Guid, or a typed id over a
    // Guid, an int or a long. A text typed id is no account's key.
    private static bool IsAccountKeyed(INamedTypeSymbol symbol)
    {
        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Aggregate", TypeArguments.Length: 1 } && IsRaskDataType(current))
            {
                var key = current.TypeArguments[0];
                return key.SpecialType is SpecialType.System_String or SpecialType.System_Int32 or SpecialType.System_Int64 ||
                       string.Equals(key.ToDisplayString(), "System.Guid", StringComparison.Ordinal) ||
                       IsAccountValue(TypedIdShape.Of(key)) || IsAccountValue(TypedIdShape.OfReferenced(key));
            }
        }

        return false;
    }

    private static bool IsAccountValue(TypedIdValue value) =>
        value is TypedIdValue.Guid or TypedIdValue.Int32 or TypedIdValue.Int64;

    /// <summary>
    ///     Rask.Auth's <c>AccountColumns</c> — the shape of the account columns generated into the app's user and shown on its
    ///     read face — when <paramref name="symbol" /> is the app's user (<see cref="IsAccount" />); otherwise null.
    /// </summary>
    public static INamedTypeSymbol? AccountColumnsOf(INamedTypeSymbol symbol) =>
        AccountOf(symbol)?.ContainingAssembly.GetTypeByMetadataName("Rask.Auth.AccountColumns");

    /// <summary>Whether <paramref name="symbol" /> says <paramref name="trait" />.</summary>
    public static bool Has(INamedTypeSymbol symbol, int trait) => (TraitsOf(symbol) & trait) == trait;

    /// <summary>
    ///     The key type of the tenant the <c>Tenant</c> property names, fully qualified — <c>global::System.Int32</c>
    ///     — or null for a tenant keyed by a <c>Guid</c>, or none. A <c>string</c> tenant's tables keep the text.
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
    ///     The key type of the tenant the <c>Tenant</c> property names, or null for a tenant keyed by a <c>Guid</c>,
    ///     or none.
    /// </summary>
    public static ITypeSymbol? TenantKeyTypeOf(INamedTypeSymbol symbol)
    {
        if (TenantOf(symbol) is not { } tenant || !TryGetIdType(tenant, out var key) || key is null)
        {
            return null;
        }

        return string.Equals(key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), "global::System.Guid", StringComparison.Ordinal)
            ? null
            : key;
    }

    /// <summary>
    ///     Whether <paramref name="type" /> is the app's tenant: it derives from Rask.Data's <c>TenantAggregate&lt;TKey&gt;</c>
    ///     (or still says the retired <c>ITenant</c>, which RASK351 moves onto that base).
    /// </summary>
    public static bool IsTenantAggregate(ITypeSymbol type)
    {
        for (var at = type as INamedTypeSymbol; at is not null; at = at.BaseType)
        {
            if (at is { Name: "TenantAggregate", Arity: 1 } && IsRaskDataType(at))
            {
                return true;
            }
        }

        return type.AllInterfaces.Any(static i => string.Equals(i.Name, "ITenant", StringComparison.Ordinal) && IsRaskDataType(i));
    }

    /// <summary>The name of the property that says whose a table is: <c>public BelongsTo&lt;Tenant&gt; Tenant { get; }</c>.</summary>
    public const string TenantMember = "Tenant";

    /// <summary>
    ///     The tenant aggregate the class names — its <c>Tenant</c> property, <c>BelongsTo&lt;Tenant&gt;</c> (or
    ///     <c>BelongsTo&lt;Tenant&gt;?</c>), at any accessibility, declared on it or a base of its own — or null when it names none.
    /// </summary>
    public static INamedTypeSymbol? TenantOf(INamedTypeSymbol symbol) => TenantPropertyOf(symbol) is { } tenant ? BelongsToShape.TargetOf(tenant.Type) : null;

    /// <summary>
    ///     The property that says whose the table is: an instance <c>Tenant</c> of type <c>BelongsTo&lt;T&gt;</c>, nullable or
    ///     not, on <paramref name="symbol" /> or a base of its own below Rask.Data's; null when there is none.
    /// </summary>
    public static IPropertySymbol? TenantPropertyOf(INamedTypeSymbol symbol)
    {
        for (var type = symbol; type is not null && !IsRaskDataType(type); type = type.BaseType)
        {
            foreach (var member in type.GetMembers(TenantMember))
            {
                if (member is IPropertySymbol { IsStatic: false, IsIndexer: false } property && BelongsToShape.TargetOf(property.Type) is not null)
                {
                    return property;
                }
            }
        }

        return null;
    }

    /// <summary>Whether <paramref name="property" /> is the one that says whose the table is (<see cref="TenantPropertyOf" />).</summary>
    public static bool IsTenantProperty(IPropertySymbol property) =>
        property.ContainingType is { } holder && SymbolEqualityComparer.Default.Equals(TenantPropertyOf(holder), property);

    /// <summary>The stamp Rask writes when a row is added: an entity's <c>CreatedAt</c>.</summary>
    public const string CreatedAtName = "CreatedAt";

    /// <summary>The stamp Rask writes on every save that changes a row: an entity's <c>UpdatedAt</c>.</summary>
    public const string UpdatedAtName = "UpdatedAt";

    /// <summary>
    ///     Whether <paramref name="property" /> is a stamp Rask writes: an instance <c>CreatedAt</c> or <c>UpdatedAt</c> of
    ///     <c>Rask.Values.Moment</c> (or a <c>DateTime</c>) on an entity, at any accessibility. Declaring it is what gives the table the column
    ///     — <c>public Moment CreatedAt { get; }</c> — and Rask stamps it on save, never a form or a factory.
    /// </summary>
    public static bool IsStamp(IPropertySymbol property) =>
        property is { IsStatic: false, IsIndexer: false } &&
        (string.Equals(property.Name, CreatedAtName, StringComparison.Ordinal) || string.Equals(property.Name, UpdatedAtName, StringComparison.Ordinal)) &&
        IsStampType(property.Type) &&
        property.ContainingType is { } holder && IsEntity(holder);

    /// <summary>
    ///     Whether <paramref name="type" /> is what a stamp may be: <c>Rask.Values.Moment</c>, a moment of the app's own
    ///     declared from it, or <c>System.DateTime</c>.
    /// </summary>
    public static bool IsStampType(ITypeSymbol type) =>
        type.SpecialType == SpecialType.System_DateTime || IsMoment(type);

    /// <summary>
    ///     Whether the read face shows the stamp <paramref name="name" />: the class declares it public — or it is the app's
    ///     user, whose stamps the build generates public. A private or protected stamp is stamped, and read only inside the class.
    /// </summary>
    public static bool ShowsStamp(INamedTypeSymbol entity, string name)
    {
        if (IsAccount(entity))
        {
            return true;
        }

        for (var type = entity; type is not null && !IsRaskDataType(type); type = type.BaseType)
        {
            if (type.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault(IsStamp) is { } stamp)
            {
                return stamp.DeclaredAccessibility == Accessibility.Public && stamp.GetMethod?.DeclaredAccessibility is null or Accessibility.Public;
            }
        }

        return false;
    }

    // Whether the class, or a base of its own below Rask.Data's, declares the stamp `name`, at any accessibility.
    private static bool DeclaresStamp(INamedTypeSymbol symbol, string name)
    {
        for (var type = symbol; type is not null && !IsRaskDataType(type); type = type.BaseType)
        {
            if (type.GetMembers(name).OfType<IPropertySymbol>().Any(IsStamp))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Whether the aggregate has a <c>Version</c>: every aggregate does, Rask's own plumbing tables aside (their
    ///     configurations say whether they have one).
    /// </summary>
    public static bool HasVersion(INamedTypeSymbol entity) => IsAggregate(entity) && Has(entity, Versioned);

    /// <summary>
    ///     Whether the row can be archived: the aggregate or child declares <c>public Moment? ArchivedAt { get; }</c>
    ///     (or <c>{ get; private set; }</c>), at any accessibility — a private one Rask stamps and filters on all the same
    ///     (<see cref="ArchivedAtOf" />). The one test every archive rule asks — the column, the read filter, the entries,
    ///     the row menu, the refusal of writes.
    /// </summary>
    public static bool IsArchivable(INamedTypeSymbol entity) => ArchivedAtOf(entity) is not null;

    /// <summary>
    ///     The <c>ArchivedAt</c> property <paramref name="entity" /> — or a base class of its own below Rask's
    ///     <c>Entity&lt;TId&gt;</c> — declares, of type <c>Rask.Values.Moment</c> or one deriving from it (a moment of the app's own), at
    ///     any accessibility: what makes a row
    ///     archivable. Null when
    ///     it declares none, or one of another type (a near miss, not an archive).
    /// </summary>
    public static IPropertySymbol? ArchivedAtOf(INamedTypeSymbol entity)
    {
        for (var type = entity; type is not null && !IsRaskDataType(type); type = type.BaseType)
        {
            foreach (var member in type.GetMembers(ArchivedAtMember))
            {
                if (member is IPropertySymbol { IsStatic: false, IsIndexer: false } property && IsMoment(property.Type))
                {
                    return property;
                }
            }
        }

        return null;
    }

    /// <summary>
    ///     Whether <paramref name="entity" /> opens <paramref name="name" /> — <c>Archive</c> or <c>Restore</c> — to callers:
    ///     it, or a base class of its own, declares a public, parameterless instance method of that name
    ///     (<c>public new void Archive() =&gt; base.Archive();</c>). What the generated <c>X.Archive(id)</c> /
    ///     <c>X.Restore(id)</c> call.
    /// </summary>
    public static bool Opens(INamedTypeSymbol entity, string name)
    {
        for (var type = entity; type is not null && !IsRaskDataType(type); type = type.BaseType)
        {
            if (type.GetMembers(name).OfType<IMethodSymbol>().Any(IsOpener))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="method" /> has an opener's shape: public, parameterless, an instance method, not generic.</summary>
    public static bool IsOpener(IMethodSymbol method) =>
        method is { MethodKind: MethodKind.Ordinary, IsStatic: false, DeclaredAccessibility: Accessibility.Public, Parameters.Length: 0, IsGenericMethod: false };

    /// <summary>
    ///     The compiler's backing field of <paramref name="property" /> when it is an auto-property — what Rask writes a
    ///     get-only <c>public Moment? ArchivedAt { get; }</c> through; null otherwise.
    /// </summary>
    public static IFieldSymbol? BackingFieldOf(IPropertySymbol property) =>
        property.ContainingType.GetMembers().OfType<IFieldSymbol>()
            .FirstOrDefault(f => SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol, property));

    private const string ArchivedAtMember = "ArchivedAt";

    /// <summary>Whether <paramref name="type" /> is <c>Rask.Values.Moment</c> or a record deriving from it: an app's own moment.</summary>
    public static bool IsMoment(ITypeSymbol type)
    {
        for (var at = type as INamedTypeSymbol; at is not null; at = at.BaseType)
        {
            if (at is { Name: "Moment", ContainingNamespace: { Name: "Values", ContainingNamespace: { Name: "Rask", ContainingNamespace.IsGlobalNamespace: true } } })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Whether the aggregate can be deleted — it declares a public <c>Delete()</c> — and so gets a generated
    ///     <c>X.Delete(id)</c> and an editor's Delete.
    /// </summary>
    public static bool IsDeletable(INamedTypeSymbol entity) => IsAggregate(entity) && Has(entity, Deletable);

    /// <summary>
    ///     Whether <paramref name="symbol" /> — or a base class of its own below <c>Aggregate&lt;TId&gt;</c> — declares a
    ///     public, parameterless instance <c>Delete()</c>: the member an aggregate opts into deletion by.
    /// </summary>
    public static bool DeclaresDelete(INamedTypeSymbol symbol)
    {
        for (var type = symbol; type is not null && !IsRaskDataType(type); type = type.BaseType)
        {
            if (type.GetMembers(DeleteMember).OfType<IMethodSymbol>().Any(static m =>
                    m is { MethodKind: MethodKind.Ordinary, IsStatic: false, DeclaredAccessibility: Accessibility.Public, Parameters.Length: 0, IsGenericMethod: false }))
            {
                return true;
            }
        }

        return false;
    }

    private const string DeleteMember = "Delete";

    /// <summary>
    ///     Whether the table is Rask's own plumbing beside the domain — it says Rask.Data's internal <c>IInfrastructure</c>
    ///     — and so gets no operation entries.
    /// </summary>
    public static bool IsInfrastructure(INamedTypeSymbol entity) => Says(entity, "IInfrastructure");

    private static bool Says(INamedTypeSymbol entity, string marker) =>
        Traits(entity).Any(t => t.Arity == 0 && string.Equals(t.Name, marker, StringComparison.Ordinal));

    // Every Rask.Data interface the class has, its bases' and the groups' halves included.
    private static IEnumerable<INamedTypeSymbol> Traits(INamedTypeSymbol symbol) =>
        symbol.AllInterfaces.Where(IsRaskDataType);
}
