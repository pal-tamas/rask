using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Api.Generators;

/// <summary>
///     Reports an endpoint mapped by hand — <c>MapGet</c>, <c>MapPost</c>, … — in an app whose API is its <c>Api</c>
///     classes (RASK273).
/// </summary>
/// <remarks>
///     A hand-mapped endpoint has no typed client, no OpenAPI entry and none of the checks an <c>Api</c> class gets at
///     compile time. An app that keeps minimal APIs on purpose sets <c>&lt;RaskMinimalApis&gt;true&lt;/RaskMinimalApis&gt;</c>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RawMinimalApiAnalyzer : DiagnosticAnalyzer
{
    internal static readonly DiagnosticDescriptor RawMinimalApi = new(
        "RASK273",
        "An endpoint is mapped by hand instead of written as an Api class",
        "'{0}(\"{1}\")' maps an endpoint by hand; write it as an Api class — [Route(\"{1}\")] on a class deriving from Api with one Query(), Create(), Update() or Delete() — or set <RaskMinimalApis>true</RaskMinimalApis> to keep minimal APIs",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "An Api class is found at compile time, gets a typed client and an OpenAPI entry, and is checked for its "
                     + "route, its inputs and its authorization. A hand-mapped endpoint gets none of that.",
        helpLinkUri: DiagnosticHelp.Link("RASK273"));

    private static readonly ImmutableHashSet<string> Maps =
        ImmutableHashSet.Create(StringComparer.Ordinal, "MapGet", "MapPost", "MapPut", "MapPatch", "MapDelete", "MapMethods");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(RawMinimalApi);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            // Rask.Api itself maps its routes by hand: the rule is for an app that has Api classes to write instead.
            if (start.Compilation.GetTypeByMetadataName("Rask.Api.Api") is not { } api
                || SymbolEqualityComparer.Default.Equals(api.ContainingAssembly, start.Compilation.Assembly)
                || (start.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue("build_property.RaskMinimalApis", out var keep)
                    && keep.Equals("true", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            start.RegisterOperationAction(Analyze, OperationKind.Invocation);
        });
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (!Maps.Contains(method.Name)
            || !string.Equals(method.ContainingType?.Name, "EndpointRouteBuilderExtensions", StringComparison.Ordinal)
            || !string.Equals(method.ContainingNamespace?.ToDisplayString(), "Microsoft.AspNetCore.Builder", StringComparison.Ordinal))
        {
            return;
        }

        var pattern = invocation.Arguments.Length > 1 && invocation.Arguments[1].Value.ConstantValue is { HasValue: true, Value: string text }
            ? text
            : "…";
        context.ReportDiagnostic(Diagnostic.Create(RawMinimalApi, invocation.Syntax.GetLocation(), method.Name, pattern));
    }
}
