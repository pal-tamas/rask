using System.Globalization;
using Rask.Core.Diagnostics;
using Rask.Core.Forms;
using Rask.Core.Querying;
using Rask.Values;
using Rask.Wire;

namespace Rask.Core.Live;

/// <summary>
///     The page a write or a load is made for, read where the flow is still the caller's: a query's read, a lifecycle hook,
///     or a handler the browser raised — and only a handler's entries are checked against what the page showed.
/// </summary>
/// <remarks>
///     Hooks, live-event handlers (<c>On(E)</c>) and work a handler started without awaiting it note what they load and check
///     nothing; a job, a request or a test's own call is on no page at all.
/// </remarks>
internal sealed class PageReads : IPageVersions
{
    private static readonly Func<IPageVersions?> Resolver = Resolve;

    // Set around a read no one page owns — a tenant's shared result — so nothing it loads is noted for any session.
    private static readonly AsyncLocal<bool> Unowned = new();

    private readonly Component _component;
    private readonly ILiveQuery? _query;
    private readonly DispatchServicesScope.Frame? _handler;

    private PageReads(Component component, ILiveQuery? query, DispatchServicesScope.Frame? handler)
    {
        _component = component;
        _query = query;
        _handler = handler;
    }

    /// <summary>Makes Rask.Data's writes ask the page (<see cref="PageVersions.Resolve" />): once, as the first page comes up.</summary>
    internal static void Register() => PageVersions.Resolve ??= Resolver;

    /// <summary>
    ///     Runs what follows on no page until the scope is disposed: a read whose result a tenant's sessions share
    ///     (<c>Query.Boxed</c>) belongs to none of them, so a <c>Find</c> inside it notes nothing — whichever session's flow
    ///     happened to start it.
    /// </summary>
    internal static NoPage None()
    {
        var before = Unowned.Value;
        Unowned.Value = true;
        return new NoPage(before);
    }

    /// <inheritdoc />
    public RowVersion? Shown(Type aggregate, Type? face, object key)
    {
        if (_handler is null)
        {
            return null;
        }

        var page = ShownVersions.Of(_component);
        var shown = page.Shown(_component, _handler.Root, aggregate, face, key, _handler.Then);
        if (page.ShownBefore?.VersionOf(aggregate, face, key) is { } before && (shown is null || before < shown))
        {
            return before;
        }

        if (shown is null)
        {
            ReportUnchecked(aggregate, key);
        }

        return shown;
    }

    /// <inheritdoc />
    public IShownAggregate? ShownToDelete(Type aggregate, Type? face, object key, RowVersion? held)
    {
        if (_handler is null)
        {
            return null;
        }

        var page = ShownVersions.Of(_component);
        var shown = page.ToDelete(_component, _handler.Root, aggregate, face, key, held, _handler.Then);
        if (page.ShownBefore?.VersionOf(aggregate, face, key) is { } before && (shown is null || before < shown.Version))
        {
            return new ShownToDelete(page, _component, aggregate, key, before, [ShownPlace.Of(before, read: null)]);
        }

        if (shown is null)
        {
            ReportUnchecked(aggregate, key, deletes: true);
        }

        return shown;
    }

    // Kept beside RASK378, which sees a projection with no Version at compile time: this sees what no analyzer can — an
    // id from a route, a field set elsewhere or a service's answer, which the page never showed at all.
    private void ReportUnchecked(Type aggregate, object key, bool deletes = false)
    {
        if (_component.RenderHandle?.IsDevelopment ?? HostMode.IsDevelopmentInScope)
        {
            // Louder for a delete, and where the page does read such rows: then the reader most likely sees this one, loaded by the page in a way
            // that says nothing of it, and a colleague's save since goes unsaid.
            var isRead = deletes || LiveQueries.Reading([aggregate]).Any(query => ReferenceEquals(query.Owner.RenderHandle, _component.RenderHandle));
            RaskDiagnostics.Report(
                isRead ? RaskLogLevel.Warning : RaskLogLevel.Information, "Rask.Data",
                string.Create(CultureInfo.InvariantCulture,
                    $"Rask: a handler on {_component.GetType().Name} wrote {aggregate.Name} {key} unchecked — the page never showed that id with a version, so there is none to check it against. Show it (a query's rows, a projection carrying its Version, or Find in a hook) for the write to be checked — see {DocsSite.Guides}transactions/#two-people-at-one-record"));
        }
    }

    /// <inheritdoc />
    public void Loaded(Type aggregate, object key, RowVersion version, object? read = null)
    {
        var note = new ShownNote(
            aggregate, key, version, System.Diagnostics.Stopwatch.GetTimestamp(),
            read is null ? null : StoredFields.OfRow(read, whole: true));
        if (_query is not null)
        {
            _query.Note(note);
        }
        else if (_handler is not null)
        {
            // Staged until the handler ends: an entry it calls after its own Find still checks what the reader saw.
            _handler.Stage(note);
        }
        else
        {
            ShownVersions.Note(_component, note);
        }
    }

    /// <inheritdoc />
    public void Saved(Type aggregate, object key, RowVersion version) =>
        ShownVersions.Of(_component).Saved(aggregate, key, version);

    /// <inheritdoc />
    public void Refused(Type aggregate, object key, RowVersion? current) =>
        ShownVersions.Of(_component).Refused(_component, aggregate, key, current);

    // No page inside a shared read; else a query's read first — it may run inside a handler's flow — then a hook's own
    // context, then the handler in progress.
    private static PageReads? Resolve()
    {
        if (Unowned.Value)
        {
            return null;
        }

        if (QueryReads.Current is { } query)
        {
            return new PageReads(query.Owner, query, handler: null);
        }

        if (SynchronizationContext.Current is LifecycleSyncContext hook)
        {
            return new PageReads(hook.Component, query: null, handler: null);
        }

        return DispatchServicesScope.Dispatching is { Owner: { } owner } frame ? new PageReads(owner, query: null, frame) : null;
    }

    /// <summary>Puts back whether the flow was on a page. A struct, so the scope allocates nothing more than the flow does.</summary>
    internal readonly struct NoPage(bool before) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => Unowned.Value = before;
    }
}
