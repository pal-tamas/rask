using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.Shutdown;

/// <summary>
///     Holds every call to a method that carries <c>[Uninterruptible]</c> through a shutdown: the call is counted as
///     running until the method has returned — or its task has ended — and a stopping host waits for it.
/// </summary>
/// <remarks>
///     <para>
///         The call site stays plain — <c>Ui.Button.OnClick(() =&gt; printers.Restart(printer.Id))</c> — because the call is
///         intercepted where it is written, from any method of the project, in a lambda or not. The rule belongs to the
///         method, not to how it was reached.
///     </para>
///     <para>
///         A call that cannot be intercepted — a generic method, a call through <c>base</c> — is RASK215, and so is the
///         method taken as a delegate (<c>UninterruptibleDelegateAnalyzer</c>), which no interceptor reaches.
///     </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class UninterruptibleCallGenerator : IIncrementalGenerator
{
    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var calls = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is InvocationExpressionSyntax,
                static (syntax, cancellation) => HeldCalls.Of(syntax, cancellation))
            .Where(static call => call is not null)
            .Collect();

        context.RegisterSourceOutput(calls, static (spc, found) => Emit(spc, found!));
    }

    private static void Emit(SourceProductionContext spc, ImmutableArray<HeldCall> found)
    {
        foreach (var call in found.Where(call => call.Unsupported is not null))
        {
            spc.ReportDiagnostic(Diagnostic.Create(
                UninterruptibleDiagnostics.Rask215,
                call.Location,
                call.Method,
                "no interceptor can be written for this call because " + call.Unsupported));
        }

        var methods = found
            .Where(call => call.Unsupported is null)
            .GroupBy(call => call.Method, System.StringComparer.Ordinal)
            .OrderBy(method => method.Key, System.StringComparer.Ordinal)
            .ToList();
        if (methods.Count == 0)
        {
            return;
        }

        spc.AddSource("__RaskUninterruptibleCalls.g.cs", SourceText.From(HeldCallEmitter.Emit(methods), Encoding.UTF8));
    }
}
