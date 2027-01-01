using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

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
    private static readonly MarkedCalls Calls = new(UninterruptibleDiagnostics.Marked);

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterSourceOutput(Calls.Of(context, HeldCalls.Of), static (spc, found) => Emit(spc, found));
    }

    private static void Emit(SourceProductionContext spc, EquatableArray<HeldCall> found)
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
