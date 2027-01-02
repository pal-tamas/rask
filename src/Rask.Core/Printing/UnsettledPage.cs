namespace Rask.Core.Printing;

/// <summary>A page whose render gave up before its work settled, so what was drawn is not the page: it is never printed.</summary>
/// <param name="Budget">The quiescence budget it had (<c>Rask:Server:QuiescenceTimeout</c>).</param>
/// <param name="Pending">What was still out, one line each — the component and whether it was a hook or a read.</param>
/// <param name="WaveCapReached">It gave up because every wave started new work, not because its time ran out.</param>
/// <param name="BrowserCallQueued">A JavaScript call was waiting for a browser, which a print never has.</param>
internal sealed record UnsettledPage(TimeSpan Budget, IReadOnlyList<string> Pending, bool WaveCapReached, bool BrowserCallQueued);
