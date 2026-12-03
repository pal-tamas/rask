using Rask.Cqrs;

namespace Rask.Outbox;

/// <summary>
///     The outbox, as a test sees it: <c>using var outbox = Outbox.Fake();</c>. An app never calls the outbox —
///     it gives a handler <see cref="IDurableHandler{TEvent}" /> and publishes or raises the event.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "MA0049:Type name should not match containing namespace", Justification = "The namespace is the package's name and the type its front door (owner, 2026-12-03); a call site imports one and calls the other.")]
public static class Outbox
{
    /// <summary>What <c>Outbox.Fake()</c> put in the way of the outbox table, for this test's flow alone.</summary>
    internal static readonly AsyncLocal<OutboxFake?> Faked = new();
}
