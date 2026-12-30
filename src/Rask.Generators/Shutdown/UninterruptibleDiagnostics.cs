using System.Linq;
using Microsoft.CodeAnalysis;
using Rask.Generators.Interception;

namespace Rask.Generators.Shutdown;

/// <summary>RASK215, which the generator (a call it cannot hold) and the analyzer (a hold that is lost) both report.</summary>
internal static class UninterruptibleDiagnostics
{
    /// <summary>RASK215: A call to an [Uninterruptible] method is not waited for at shutdown.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Rask.Core;
    ///
    /// public sealed class Dispatcher
    /// {
    ///     private int _sent;
    ///
    ///     [Uninterruptible]
    ///     public void Send<T>(T row) => _sent++;
    ///
    ///     public void SendOne() => Send(3);   // RASK215
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Rask.Core;
    ///
    /// public sealed class Dispatcher
    /// {
    ///     private int _sent;
    ///
    ///     [Uninterruptible]
    ///     public void Send(int row) => _sent++;
    ///
    ///     public void SendOne() => Send(3);
    /// }
    ///     ]]></code>
    /// </example>
    public static readonly DiagnosticDescriptor Rask215 = new(
        "RASK215",
        "A call to an [Uninterruptible] method is not waited for at shutdown",
        "'{0}' is not waited for at shutdown here: {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        "Every call to an [Uninterruptible] method is held by an interceptor the build writes where the call is written, "
        + "so a stopping host waits for it. A call it cannot reach runs unheld: the method taken as a delegate, a call "
        + "through an interface member or base method that is not marked, or a call no interceptor can be written for "
        + "(a generic method, a call through base, an awaitable other than Task or ValueTask).",
        DiagnosticHelp.Link("RASK215"));

    /// <summary>Whether <paramref name="method" /> carries <c>[Uninterruptible]</c>.</summary>
    public static bool Marked(IMethodSymbol method) =>
        method.GetAttributes().Any(a => CallShape.Is(a.AttributeClass, "Rask.Core", "UninterruptibleAttribute"));

    /// <summary>The method as a stopping host names it: <c>PrinterWork.Reset</c>.</summary>
    public static string ShortName(IMethodSymbol method) => method.ContainingType.Name + "." + method.Name;
}
