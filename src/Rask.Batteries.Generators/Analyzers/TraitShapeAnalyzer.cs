using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK146 — a <c>Tenant</c> reference the class cannot carry: on a child entity, or naming an aggregate that is not the
///     app's tenant.
/// </summary>
/// <remarks>
///     A child belongs to its root's tenant, and a table belonging to another aggregate would be filtered by a key that
///     names no tenant: an error, because the model would otherwise quietly build what the class does not read.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TraitShapeAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rask146 = new(
        "RASK146",
        "A Tenant the class cannot carry",
        "'{0}' says {1}, but {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A row declares its tenant with 'public BelongsTo<Tenant> Tenant { get; }' on its aggregate. On a "
                     + "child entity, which belongs to its root's tenant, or naming an aggregate other than the app's tenant "
                     + "(the one deriving from TenantAggregate), it is a table the model would build otherwise than the class reads.",
        helpLinkUri: DiagnosticHelp.Link("RASK146"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask146);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            // The app's tenant is looked for only when a table names an aggregate that does not say ITenant: an app's
            // tables name the tenant, so the walk is a test assembly's, once.
            var compilation = start.Compilation;
            var theTenant = new Lazy<INamedTypeSymbol?>(() => TheTenant(compilation.Assembly.GlobalNamespace));
            start.RegisterSymbolAction(context => Analyze(context, theTenant), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, Lazy<INamedTypeSymbol?> theTenant)
    {
        if (context.Symbol is not INamedTypeSymbol { TypeKind: TypeKind.Class } type)
        {
            return;
        }

        if (AggregateShape.TenantPropertyOf(type) is not { } property || AggregateShape.TenantOf(type) is not { } tenant)
        {
            return;
        }

        // On the class that declares it, not on each one deriving from it.
        if (!SymbolEqualityComparer.Default.Equals(property.ContainingType, type))
        {
            return;
        }

        var location = property.Locations.FirstOrDefault() ?? type.Locations.FirstOrDefault();
        var said = $"'{property.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)} Tenant'";
        if (AggregateShape.IsEntity(type) && !AggregateShape.IsAggregate(type))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask146, location, type.Name, said,
                "it is a child entity, which belongs to its root's tenant; declare the Tenant on its aggregate"));
        }

        if (!AggregateShape.IsTenantAggregate(tenant) && theTenant.Value is { } appTenant)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask146, location, type.Name, said,
                $"'{appTenant.Name}' is the app's tenant; declare 'public BelongsTo<{appTenant.Name}> Tenant {{ get; }}'"));
        }
    }

    // The one aggregate of this assembly that says ITenant, or null for none or several (RASK113 says that).
    private static INamedTypeSymbol? TheTenant(INamespaceSymbol root)
    {
        INamedTypeSymbol? found = null;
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
                else if (member is INamedTypeSymbol { TypeKind: TypeKind.Class, IsAbstract: false } candidate &&
                         SaysTenant(candidate) && AggregateShape.IsAggregate(candidate))
                {
                    if (found is not null)
                    {
                        return null;
                    }

                    found = candidate;
                }
            }
        }

        return found;
    }

    private static bool SaysTenant(INamedTypeSymbol type) => AggregateShape.IsTenantAggregate(type);
}
