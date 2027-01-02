namespace Rask.Core;

/// <summary>
///     Work a shutdown must not cut in the middle: while a call to this method runs, the host's stop waits for it —
///     its live session, its scope and its services stay up until it returns, bounded by the host's
///     <c>HostOptions.ShutdownTimeout</c> (<c>rask deploy</c>'s <c>"stopTimeout"</c>, less 5 seconds).
/// </summary>
/// <remarks>
///     <para>
///         Mark what talks to a device and must finish what it began — a restart, a programming window opened and
///         closed again. The call site stays plain: <c>Ui.Button.OnClick(() =&gt; printers.Restart(printer.Id))</c>. Every
///         call to the method the project compiles is held, in a lambda or not, by an interceptor the build writes
///         around it; a call that cannot be held — the method taken as a delegate, a generic method — is RASK215.
///     </para>
///     <para>
///         A call that begins after the stop began still runs, and is waited for in the same budget: it is someone's
///         click, and short. Long work belongs in a job enqueued <c>.Uninterruptible()</c>, which a deploy waits out
///         before it stops the running version at all.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class UninterruptibleAttribute : Attribute;
