namespace Rask;

/// <summary>
///     Runs a static method off the thread that draws the page. The call site does not change:
///     <c>var rows = await Workbooks.Read(bytes, 1000, cancellationToken);</c>
/// </summary>
/// <remarks>
///     <para>
///         The method is static and returns a <see cref="Task" /> or a <see cref="Task{TResult}" />. Every call to it is
///         intercepted where it is written. In a browser app the call goes to one Web Worker that runs a second .NET
///         runtime beside the page, so long synchronous work — <c>Xlsx.Read</c> of a large workbook, a big XML parse —
///         no longer freezes the page while it runs. The worker starts the first time such a method is called (or at
///         boot, with <c>c.OffThread.Warm = true</c>), and the arguments and the result cross as the generated wire
///         encoding, with a <see cref="byte" /> array moved as binary rather than base64.
///     </para>
///     <para>
///         A parameter whose type the worker has as a service — <see cref="HttpClient" />, <c>ILogger&lt;T&gt;</c>,
///         <c>ILoggerFactory</c> — is the worker's own there; every other parameter is carried across. A trailing
///         <see cref="CancellationToken" /> is the call's cancellation: cancelling answers the caller at once, and a
///         method that never looks at it is stopped by restarting the worker.
///     </para>
///     <para>
///         On the server the method runs on the thread pool, so the page's live session stays responsive while it
///         works.
///     </para>
///     <para>
///         The worker has nothing of the page — no DOM, no <c>IJSRuntime</c>, no signed-in user. A method that asks for a
///         page service, or that is not static, is a build error (RASK123); an argument or a result with no wire encoding
///         is RASK053.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class OffThreadAttribute : Attribute;
