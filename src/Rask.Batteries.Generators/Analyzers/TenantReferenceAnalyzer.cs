using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK238 — an aggregate that names a tenant's aggregate and does not belong to the tenant itself.
/// </summary>
/// <remarks>
///     <para>
///         Tenant ownership is <c>IBelongsTo&lt;TTenant&gt;</c> on the aggregate, and nothing else: its children belong
///         to the same tenant at any depth, and an aggregate that says nothing is shared by every tenant. One that holds
///         a tenant-owned aggregate's typed id, a <c>BelongsTo&lt;X&gt;</c> of it, or a key named <c>{X}Id</c> of its
///         key type — itself or in one of its children — would be shared while pointing at one tenant's row.
///     </para>
///     <para>
///         A <c>HasMany</c> of another aggregate's rows (dependents) is not a reference: those rows name this one. The
///         tenant aggregate itself (<c>ITenant</c>) is not asked.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TenantReferenceAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic property naming the tenant's metadata name, for the quick-fix.</summary>
    public const string TenantProperty = "Tenant";

    /// <summary>RASK238: An aggregate names a tenant's aggregate but belongs to no tenant.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Tenant : Aggregate<int>, ITenant { }
    ///
    /// public sealed partial class Product : Aggregate<ProductId>, IBelongsTo<Tenant> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Product> Product { get; private set; }   // RASK238
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Tenant : Aggregate<int>, ITenant { }
    ///
    /// public sealed partial class Product : Aggregate<ProductId>, IBelongsTo<Tenant> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>, IBelongsTo<Tenant>
    /// {
    ///     public BelongsTo<Product> Product { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask238 = new(
        "RASK238",
        "An aggregate names a tenant's aggregate but belongs to no tenant",
        "'{0}' names '{1}' ({2}), which belongs to a tenant, but '{0}' says no IBelongsTo<{3}>: unmarked, it is shared by every tenant. Say IBelongsTo<{3}> on '{0}'.",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Tenant ownership is IBelongsTo<Tenant> on the aggregate: its children belong to the same tenant, and an "
                     + "aggregate with no marker is shared by every tenant. An aggregate that names a tenant-owned aggregate "
                     + "by its typed id, a BelongsTo<T> or a foreign key belongs to that tenant too, and says so.",
        helpLinkUri: DiagnosticHelp.Link("RASK238"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask238);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            // The tenant-owned aggregates of this assembly, by their key type: walked once, and only when an unmarked
            // aggregate is met.
            var compilation = start.Compilation;
            var owned = new Lazy<List<INamedTypeSymbol>>(() => Owned(compilation.Assembly.GlobalNamespace));
            start.RegisterSymbolAction(context => Analyze(context, owned), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, Lazy<List<INamedTypeSymbol>> owned)
    {
        if (context.Symbol is not INamedTypeSymbol { TypeKind: TypeKind.Class } type ||
            !AggregateShape.IsMappedEntity(type) || !AggregateShape.IsAggregate(type) ||
            AggregateShape.TenantOf(type) is not null || SaysTenant(type))
        {
            return;
        }

        foreach (var (property, target) in References(type, owned))
        {
            if (AggregateShape.TenantOf(target) is not { } tenant)
            {
                continue;
            }

            var properties = ImmutableDictionary<string, string?>.Empty.Add(TenantProperty, MetadataName(tenant));
            context.ReportDiagnostic(Diagnostic.Create(
                Rask238, type.Locations.FirstOrDefault(), properties, type.Name, target.Name, property.Name, tenant.Name));
            return;
        }
    }

    // Every aggregate the type and its children name, with the property that names it.
    private static IEnumerable<(IPropertySymbol Property, INamedTypeSymbol Target)> References(
        INamedTypeSymbol aggregate, Lazy<List<INamedTypeSymbol>> owned)
    {
        var seen = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default) { aggregate };
        var pending = new Stack<INamedTypeSymbol>();
        pending.Push(aggregate);
        while (pending.Count > 0)
        {
            foreach (var property in PropertiesOf(pending.Pop()))
            {
                var held = Underlying(property.Type);
                if (Child(held) is { } child)
                {
                    if (seen.Add(child))
                    {
                        pending.Push(child);
                    }

                    continue;
                }

                if (Target(property.Name, held, owned) is { } target)
                {
                    yield return (property, target);
                }
            }
        }
    }

    // BelongsTo<X>, a BelongsToMany<X>, X's typed id, or {X}Id of X's key type.
    private static INamedTypeSymbol? Target(string name, ITypeSymbol held, Lazy<List<INamedTypeSymbol>> owned)
    {
        if (BelongsToShape.ManyTargetOf(held) is { } many)
        {
            return many;
        }

        if (held is INamedTypeSymbol { Name: "BelongsTo", TypeArguments.Length: 1 } belongsTo && IsRaskData(belongsTo))
        {
            return belongsTo.TypeArguments[0] as INamedTypeSymbol;
        }

        foreach (var candidate in owned.Value)
        {
            if (!AggregateShape.TryGetIdType(candidate, out var key) || key is null ||
                !SymbolEqualityComparer.Default.Equals(key, held))
            {
                continue;
            }

            if (!IsPrimitiveKey(key) || string.Equals(name, candidate.Name + "Id", StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        return null;
    }

    // A key a plain column holds — a number, a Guid, a string — names an aggregate only by the {X}Id convention.
    private static bool IsPrimitiveKey(ITypeSymbol type) =>
        type.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_String ||
        string.Equals(type.ToDisplayString(), "System.Guid", StringComparison.Ordinal);

    // The child entity a collection holds; a collection of aggregates is dependents, not a part, and one of references names
    // parts of another.
    private static INamedTypeSymbol? Child(ITypeSymbol type) =>
        type is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } collection &&
        BelongsToShape.ManyTargetOf(type) is null &&
        collection.TypeArguments[0] is INamedTypeSymbol element &&
        !string.Equals(collection.Name, "BelongsTo", StringComparison.Ordinal) &&
        collection.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T &&
        AggregateShape.IsEntity(element) && !AggregateShape.IsAggregate(element)
            ? element
            : null;

    private static IEnumerable<IPropertySymbol> PropertiesOf(INamedTypeSymbol type)
    {
        for (var current = type; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
        {
            if (IsRaskData(current))
            {
                yield break;
            }

            foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (!property.IsStatic && !property.IsIndexer)
                {
                    yield return property;
                }
            }
        }
    }

    private static ITypeSymbol Underlying(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;

    private static List<INamedTypeSymbol> Owned(INamespaceSymbol root)
    {
        var found = new List<INamedTypeSymbol>();
        var pending = new Stack<INamespaceOrTypeSymbol>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            foreach (var member in pending.Pop().GetMembers())
            {
                if (member is INamespaceSymbol space)
                {
                    pending.Push(space);
                }
                else if (member is INamedTypeSymbol { TypeKind: TypeKind.Class } candidate)
                {
                    pending.Push(candidate);
                    if (AggregateShape.IsMappedEntity(candidate) && AggregateShape.IsAggregate(candidate) &&
                        AggregateShape.TenantOf(candidate) is not null)
                    {
                        found.Add(candidate);
                    }
                }
            }
        }

        return found;
    }

    private static bool SaysTenant(INamedTypeSymbol type) =>
        type.AllInterfaces.Any(static face => string.Equals(face.Name, "ITenant", StringComparison.Ordinal) && IsRaskData(face));

    private static bool IsRaskData(ISymbol symbol) =>
        string.Equals(symbol.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal);

    private static string MetadataName(INamedTypeSymbol type)
    {
        if (type.ContainingType is { } outer)
        {
            return MetadataName(outer) + "+" + type.MetadataName;
        }

        return type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." + type.MetadataName : type.MetadataName;
    }
}
