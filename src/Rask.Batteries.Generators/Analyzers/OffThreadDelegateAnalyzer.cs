using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK350 — an <c>[OffThread]</c> method taken as a delegate: <c>Func&lt;Task&lt;int&gt;&gt; read = Workbooks.Ping;</c>,
///     <c>.OnClick(Workbooks.Refresh)</c>.
/// </summary>
/// <remarks>
///     The method leaves the page's thread through an interceptor written around each call (<c>OffThreadGenerator</c>).
///     A method group is no call: the delegate is invoked later, where no interceptor reaches, and the method runs on the
///     thread that invokes it — in a browser the page's own, which it then holds. It still compiles and works, slowly, so
///     a warning; a lambda that calls the method (<c>() =&gt; Workbooks.Ping()</c>) is intercepted.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class OffThreadDelegateAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK350: An [OffThread] method is taken as a delegate.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public static class Reports
    /// {
    ///     [OffThread]
    ///     public static Task<string> Build() => Task.FromResult("report");
    /// }
    ///
    /// public static class Page
    /// {
    ///     public static Func<Task<string>> Later() => Reports.Build;   // RASK350
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public static class Reports
    /// {
    ///     [OffThread]
    ///     public static Task<string> Build() => Task.FromResult("report");
    /// }
    ///
    /// public static class Page
    /// {
    ///     public static Func<Task<string>> Later() => () => Reports.Build();
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask350 = new(
        "RASK350",
        "An [OffThread] method is taken as a delegate",
        "'{0}' is taken as a delegate, so it runs on whatever thread invokes the delegate, not off the page's — call it "
        + "in a lambda: () => {1}(…)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "An [OffThread] method is sent to the page's Web Worker, or to the thread pool, by an interceptor the "
                     + "build writes around each call. A method group is not a call: the delegate is invoked later, where "
                     + "no interceptor reaches, so the method runs on the thread that invokes it — in a browser, the page's. "
                     + "Wrap the call in a lambda, which is intercepted.",
        helpLinkUri: DiagnosticHelp.Link("RASK350"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask350);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.OffThreadAttribute") is not null)
            {
                start.RegisterOperationAction(Analyze, OperationKind.MethodReference);
            }
        });
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var reference = (IMethodReferenceOperation)context.Operation;
        var method = reference.Method.ReducedFrom ?? reference.Method.OriginalDefinition;
        if (!OffThreadShape.Marked(method) || InNameOf(reference))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask350,
            reference.Syntax.GetLocation(),
            method.ContainingType.Name + "." + method.Name,
            method.ContainingType.Name + "." + method.Name));
    }

    private static bool InNameOf(IOperation operation)
    {
        for (var at = operation.Parent; at is not null; at = at.Parent)
        {
            if (at is INameOfOperation)
            {
                return true;
            }
        }

        return false;
    }
}
