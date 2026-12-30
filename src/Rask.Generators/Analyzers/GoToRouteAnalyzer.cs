using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Rask.Generators.Analyzers;

// RASK243 — a page of the app is gone to by its route, and only so: `Routes.DriversPage().Go()`. `Go.To` takes a raw
// path, and a RouteUrl handed to it still compiles — through RouteUrl's implicit conversion to string — while losing
// the page it names; the quick-fix turns `Go.To(x)` into `x.Go()`.
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class GoToRouteAnalyzer : DiagnosticAnalyzer
{
    private const string GoFullName = "Rask.Core.Go";
    private const string RouteUrlFullName = "Rask.Core.Routing.RouteUrl";

    /// <summary>RASK243: A route is gone to by its own Go().</summary>
    /// <example>
    ///     <code><![CDATA[
    /// [Route("/products")]
    /// public sealed partial class ProductsPage : Component
    /// {
    ///     protected override Component? Render() => P["Products"];
    /// }
    ///
    /// public static class Moves
    /// {
    ///     public static void Open() => Go.To(Routes.ProductsPage());   // RASK243
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// [Route("/products")]
    /// public sealed partial class ProductsPage : Component
    /// {
    ///     protected override Component? Render() => P["Products"];
    /// }
    ///
    /// public static class Moves
    /// {
    ///     public static void Open() => Routes.ProductsPage().Go();
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask243 = new(
        "RASK243",
        "A route is gone to by its own Go()",
        "Go to the route with '{0}.Go()' — Go.To takes a raw path, and a route handed to it is turned into one",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        "Navigation to a page of the app is Routes.X(…).Go(), one way, typed end to end. Go.To(string) is for a path "
        + "that is no page of the app; a RouteUrl given to it converts to its text and goes there as a raw path.",
        DiagnosticHelp.Link("RASK243"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask243);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            var go = start.Compilation.GetTypeByMetadataName(GoFullName);
            var routeUrl = start.Compilation.GetTypeByMetadataName(RouteUrlFullName);
            if (go is null || routeUrl is null)
            {
                return;
            }

            start.RegisterOperationAction(ctx => Analyze(ctx, go, routeUrl), OperationKind.Invocation);
        });
    }

    private static void Analyze(OperationAnalysisContext context, INamedTypeSymbol go, INamedTypeSymbol routeUrl)
    {
        var invocation = (IInvocationOperation)context.Operation;
        if (!string.Equals(invocation.TargetMethod.Name, "To", StringComparison.Ordinal)
            || !SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ContainingType, go)
            || invocation.Arguments.Length != 1
            || invocation.Arguments[0].Value is not IConversionOperation { IsImplicit: true } conversion
            || !SymbolEqualityComparer.Default.Equals(conversion.Operand.Type, routeUrl))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask243, invocation.Syntax.GetLocation(), conversion.Operand.Syntax.ToString()));
    }
}
