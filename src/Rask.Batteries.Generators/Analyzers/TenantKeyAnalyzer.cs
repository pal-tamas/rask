using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK375 — an aggregate that keeps a tenant key and does not belong to the tenant.
/// </summary>
/// <remarks>
///     <para>
///         Tenant ownership is <c>IBelongsTo&lt;TTenant&gt;</c> on the aggregate, and nothing else: a member's name never turns
///         the tenant filter on. An aggregate root — the app's user included — that declares a <c>TenantId</c>, or names the
///         tenant aggregate (the one that says <c>ITenant</c>) by a <c>BelongsTo&lt;Tenant&gt;</c>, its typed id or a
///         <c>{Tenant}Id</c> of its key type, puts its rows in tenants while every tenant reads and writes them all. A
///         user of that shape signs in to its tenant while every other tenant's accounts are theirs to read.
///     </para>
///     <para>
///         Rask's own tables (<c>IInfrastructure</c>) keep a tenant as data and are not asked, nor is the tenant aggregate
///         itself. A child keeps its root's tenant and is not asked either: its root is.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TenantKeyAnalyzer : DiagnosticAnalyzer
{
    private const string TenantId = "TenantId";

    /// <summary>RASK375: An aggregate keeps a tenant key but belongs to no tenant.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Tenant : Aggregate<Guid>, ITenant { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public Guid? TenantId { get; private set; }   // RASK375
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Tenant : Aggregate<Guid>, ITenant { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>, IBelongsTo<Tenant>
    /// {
    ///     public Guid? TenantId { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask375 = new(
        "RASK375",
        "An aggregate keeps a tenant key but belongs to no tenant",
        "'{0}' keeps a tenant in '{1}' but says no IBelongsTo<…>: nothing keeps its rows apart, so every tenant reads and writes every other tenant's. {2}.",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Tenant ownership is IBelongsTo<Tenant> on the aggregate, and a member's name never turns the tenant filter "
                     + "on. An aggregate — the app's user included — that declares a TenantId or names the tenant aggregate "
                     + "belongs to that tenant and says so; without it its rows are every tenant's to read and write.",
        helpLinkUri: DiagnosticHelp.Link("RASK375"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask375);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            // The aggregates of this assembly that say ITenant: walked once, and only when an unmarked aggregate is met.
            var compilation = start.Compilation;
            var tenants = new Lazy<List<INamedTypeSymbol>>(() => Tenants(compilation.Assembly.GlobalNamespace));
            start.RegisterSymbolAction(context => Analyze(context, tenants), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, Lazy<List<INamedTypeSymbol>> tenants)
    {
        if (context.Symbol is not INamedTypeSymbol { TypeKind: TypeKind.Class } type ||
            !AggregateShape.IsMappedEntity(type) || !AggregateShape.IsAggregate(type) ||
            AggregateShape.TenantOf(type) is not null || SaysTenant(type) || AggregateShape.IsInfrastructure(type))
        {
            return;
        }

        foreach (var property in PropertiesOf(type))
        {
            var held = Underlying(property.Type);
            var tenant = string.Equals(property.Name, TenantId, StringComparison.Ordinal)
                ? OnlyTenant(tenants.Value)
                : Tenant(property.Name, held, tenants.Value);
            if (tenant is null && !string.Equals(property.Name, TenantId, StringComparison.Ordinal))
            {
                continue;
            }

            var properties = tenant is null
                ? ImmutableDictionary<string, string?>.Empty
                : ImmutableDictionary<string, string?>.Empty.Add(TenantReferenceAnalyzer.TenantProperty, MetadataName(tenant));
            var fix = tenant is null
                ? "Say IBelongsTo<Tenant> on '" + type.Name + "', naming the tenant aggregate, or drop the property"
                : "Say IBelongsTo<" + tenant.Name + "> on '" + type.Name + "'";
            context.ReportDiagnostic(Diagnostic.Create(
                Rask375, type.Locations.FirstOrDefault(), properties, type.Name, property.Name, fix));
            return;
        }
    }

    // The app's tenant aggregate when it has exactly one: what a TenantId names, and what the quick-fix adds.
    private static INamedTypeSymbol? OnlyTenant(List<INamedTypeSymbol> tenants) => tenants.Count == 1 ? tenants[0] : null;

    // The tenant aggregate the property names: BelongsTo<Tenant>, the tenant's typed id, or {Tenant}Id of its key type.
    private static INamedTypeSymbol? Tenant(string name, ITypeSymbol held, List<INamedTypeSymbol> tenants)
    {
        if (held is INamedTypeSymbol { Name: "BelongsTo", TypeArguments.Length: 1 } belongsTo && IsRaskData(belongsTo))
        {
            return tenants.FirstOrDefault(t => SymbolEqualityComparer.Default.Equals(t, belongsTo.TypeArguments[0]));
        }

        foreach (var tenant in tenants)
        {
            if (!AggregateShape.TryGetIdType(tenant, out var key) || key is null || !SymbolEqualityComparer.Default.Equals(key, held))
            {
                continue;
            }

            if (!IsPrimitiveKey(key) || string.Equals(name, tenant.Name + "Id", StringComparison.Ordinal))
            {
                return tenant;
            }
        }

        return null;
    }

    // A key a plain column holds — a number, a Guid, a string — names the tenant only by the {Tenant}Id convention.
    private static bool IsPrimitiveKey(ITypeSymbol type) =>
        type.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_String ||
        string.Equals(type.ToDisplayString(), "System.Guid", StringComparison.Ordinal);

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

    private static List<INamedTypeSymbol> Tenants(INamespaceSymbol root)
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
                    if (AggregateShape.IsMappedEntity(candidate) && AggregateShape.IsAggregate(candidate) && SaysTenant(candidate))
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
