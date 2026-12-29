using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

// RASK372 — `builder.Services.AddRask(…)` on a host builder that has its own `builder.AddRask(…)`. The service
// collection's AddRask registers the app's own classes its pages ask for there and then, so one the app registers after
// it sits beside a second registration; the builder's registers them when the host is built, after everything, once.
// Reported only where the receiver is a host builder's `Services` — a bare service collection (a test's, a fixture's)
// has no builder to move to.
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ServicesAddRaskAnalyzer : DiagnosticAnalyzer
{
    private const string HostBuilderMetadataName = "Microsoft.Extensions.Hosting.IHostApplicationBuilder";

    /// <summary>RASK372: AddRask belongs on the host builder.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// var builder = WebApplication.CreateBuilder();
    /// builder.Services.AddRask(culture: Culture.Hu);   // RASK372
    ///     ]]></code>
    ///     <code><![CDATA[
    /// var builder = WebApplication.CreateBuilder();
    /// builder.AddRask(culture: Culture.Hu);
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask372 = new(
        "RASK372",
        "AddRask belongs on the host builder",
        "Call AddRask on the builder: '{0}.AddRask(…)' registers the app's own classes once, after everything Program.cs "
        + "registers, where '{0}.Services.AddRask(…)' registers them before what follows it",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Rask registers the app's own classes a page or a component asks for in its constructor. The "
                     + "builder's AddRask does it when the host is built, so a class Program.cs registers itself — before "
                     + "or after the call — is registered once. The service collection's AddRask does it at the call, so "
                     + "one registered after it is a second registration beside the first.",
        helpLinkUri: DiagnosticHelp.Link("RASK372"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask372);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(HostBuilderMetadataName) is not { } hostBuilder)
            {
                return;
            }

            start.RegisterSyntaxNodeAction(c => Analyze(c, hostBuilder), SyntaxKind.InvocationExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol hostBuilder)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (invocation.Expression is not MemberAccessExpressionSyntax
            {
                Name.Identifier.ValueText: "AddRask",
                Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Services", Expression: var builder },
            } call)
        {
            return;
        }

        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method
            || !string.Equals(method.ContainingAssembly?.Name, "Rask.Server", StringComparison.Ordinal)
            || !string.Equals(method.ContainingType?.Name, "RaskEndpointExtensions", StringComparison.Ordinal)
            || context.SemanticModel.GetTypeInfo(builder, context.CancellationToken).Type is not { } builderType
            || !IsHostBuilder(builderType, hostBuilder))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask372, call.Name.GetLocation(), builder.ToString()));
    }

    private static bool IsHostBuilder(ITypeSymbol type, INamedTypeSymbol hostBuilder) =>
        SymbolEqualityComparer.Default.Equals(type, hostBuilder)
        || type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, hostBuilder));
}
