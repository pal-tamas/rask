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
    private const string BelongsTo = "IBelongsTo";

    // Mirrors Rask.Data.TraitSet. A generator targets netstandard2.0 and never loads the runtime assembly, so the
    // values are restated here and pinned against the enum by a test.
    public const int Created = 1;
    public const int Updated = 2;
    public const int Versioned = 4;
    public const int CreateModel = 8;
    public const int UpdateModel = 16;
    public const int Deletable = 32;
    public const int PerTenant = 128;
    public const int Broadcast = 256;

    // Not a TraitSet member: no marker says it, the ArchivedAt property does (ArchivedAtOf). Pinned against
    // Rask.Data's internal ConventionRegistry.Archivable by a test. Clear of every bit TraitSet names or has named.
    public const int Archivable = 1024;

    /// <summary>
    ///     The traits <paramref name="symbol" /> says — <c>Aggregate&lt;Guid&gt;, IHasTimestamps</c>, and an
    ///     <c>ArchivedAt</c> it declares — as <c>Rask.Data.TraitSet</c> bits. None when it says none: a table carries only
    ///     what it asks for.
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
        foreach (var trait in Traits(symbol))
        {
            traits |= TraitOf(trait);
        }

        if (IsArchivable(symbol))
        {
            traits |= Archivable;
        }

        // Deletion is opted into by a member, not a trait: `public new void Delete() => base.Delete();`.
        if (IsAggregate(symbol) && DeclaresDelete(symbol))
        {
            traits |= Deletable;
        }

        // An account's IBelongsTo<Tenant> types its optional TenantId and refers to the tenant, and partitions nothing:
        // sign-in finds an account before it knows its tenant, and an administrator belongs to none. Rask.Auth maps it.
        return IsAccount(symbol) ? (traits | AccountTraits) & ~PerTenant : traits;
    }

    // What the generated account partial says — IHasTimestamps, IVersioned — and the public Delete() it declares.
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

    /// <summary>
    ///     Whether the row can be archived: the aggregate or child declares <c>public Timestamp? ArchivedAt { get; }</c>
    ///     (or <c>{ get; private set; }</c>), at any accessibility — a private one Rask stamps and filters on all the same
    ///     (<see cref="ArchivedAtOf" />). The one test every archive rule asks — the column, the read filter, the entries,
    ///     the row menu, the refusal of writes.
    /// </summary>
    public static bool IsArchivable(INamedTypeSymbol entity) => ArchivedAtOf(entity) is not null;

    /// <summary>
    ///     The <c>ArchivedAt</c> property <paramref name="entity" /> — or a base class of its own below Rask's
    ///     <c>Entity&lt;TId&gt;</c> — declares, of type <c>Rask.Values.Moment</c> or one deriving from it (<c>Timestamp</c>), at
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
    ///     get-only <c>public Timestamp? ArchivedAt { get; }</c> through; null otherwise.
    /// </summary>
    public static IFieldSymbol? BackingFieldOf(IPropertySymbol property) =>
        property.ContainingType.GetMembers().OfType<IFieldSymbol>()
            .FirstOrDefault(f => SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol, property));

    private const string ArchivedAtMember = "ArchivedAt";

    // Rask.Values.Moment or any record deriving from it — Timestamp among them.
    private static bool IsMoment(ITypeSymbol type)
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

    /// <summary>Whether the table is plumbing beside the domain — it says <c>IInfrastructure</c> — and so gets no operation entries.</summary>
    public static bool IsInfrastructure(INamedTypeSymbol entity) => Says(entity, "IInfrastructure");

    private static bool Says(INamedTypeSymbol entity, string marker) =>
        Traits(entity).Any(t => t.Arity == 0 && string.Equals(t.Name, marker, StringComparison.Ordinal));

    // Every Rask.Data interface the class has, its bases' and the groups' halves included.
    private static IEnumerable<INamedTypeSymbol> Traits(INamedTypeSymbol symbol) =>
        symbol.AllInterfaces.Where(IsRaskDataType);

    private static int TraitOf(INamedTypeSymbol trait)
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
            BelongsTo => PerTenant,
            "IBroadcasts" => Broadcast,
            _ => 0,
        };
    }
}
