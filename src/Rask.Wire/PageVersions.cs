namespace Rask.Wire;

/// <summary>
///     The page the work in progress belongs to, as far as the versions it showed go: what a write asks before it runs
///     (<see cref="IPageVersions" />).
/// </summary>
/// <remarks>
///     Rask.Core registers <see cref="Resolve" /> as its first page, query or hook comes up; until then, and outside any
///     page — a job, an HTTP request, a test's direct call, a live-event handler — <see cref="Page" /> is null and a write
///     is checked from its own load to its own save, as it always was.
/// </remarks>
internal static class PageVersions
{
    /// <summary>Finds the page of the flow in progress, read where the flow is still the caller's.</summary>
    internal static Func<IPageVersions?>? Resolve { get; set; }

    /// <summary>The page of the flow in progress, or null outside any; read once, before the write's first await.</summary>
    internal static IPageVersions? Page => Resolve?.Invoke();
}
