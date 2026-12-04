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
    private const string BelongsToTenantThrough = "IBelongsToTenantThrough";
    private const string SharedBy = "ISharedBy";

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
    // number is one the app keeps itself — User.Current reads it, and nothing signs it in.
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
}
