namespace Rask.Core.Printing;

/// <summary>A rendered document and the app path it answers at, without the host's path base.</summary>
/// <param name="Html">The whole document.</param>
/// <param name="Path">The path it answers at.</param>
/// <param name="Unsettled">What the page was still waiting for when its budget ran out; null when it settled.</param>
internal sealed record PrintablePage(string Html, string Path, UnsettledPage? Unsettled = null);
