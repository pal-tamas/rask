using Rask.Core.Diagnostics;
using Rask.Core.Live;

namespace Rask;

// A search the page answers through `Search` (#1284): the select asks, holds the answer, and draws it.
//
// Flux's backend search is the page's own state — `:filter="false"`, a `$search` the search field writes with
// `wire:model.live.debounce`, and options rendered from a query over it — and both apps wrote that state out as a
// component of their own. Here the select holds it. It asks for "" when it mounts, so the list opens on the first
// few; then for what was typed, once typing pauses. The answer replaces the rows the page wrote as children, which
// are the rows until the first answer is here — the one option the value holds, so the select can name it before
// anything is found. An answer to a question asked before the last one is dropped.
//
// A picked option is never lost to a search that does not bring it: it stays in the list, first, in the order it
// was picked, so it can be seen and taken off. A row is kept for as long as the value holds it, and no longer.
public abstract partial class UiSelectControl<T>
{
    // The rows the last answer brought; null until one has come.
    private Component?[]? _found;

    // The picked options, each as a row last drew it: what the list goes on offering when an answer leaves one out.
    private (T Value, UiSelectOption Option)[] _remembered = [];

    // How many rows of this render are picked ones the answer did not bring.
    private int _keptCount;

    // Which question was asked last.
    private int _asked;

    // What was asked last, and of which search: a page that hands another search — one over the rows it has read
    // since — is asked it again.
    private string _question = string.Empty;
    private Fn<string, Task<IEnumerable<Component?>>>? _askedOf;

    /// <summary>Whether the page answers what is typed through <see cref="Search" />.</summary>
    private bool Asks => Asked is not null;

    /// <inheritdoc />
    // Before anything is typed the list offers what an empty search finds. A server page waits for it, so the first
    // HTML already carries the rows.
    protected override Task OnMount() => Asks ? AnswerOutsideTheWalk(string.Empty) : Task.CompletedTask;

    /// <inheritdoc />
    // A search the page hands over in a later render is asked again what the last one was asked. The page builds the
    // select as soon as it renders it — a filter in a closed panel, a picker whose rows a query is still reading — so
    // the first answer can come from a search over no rows at all, and the list opened on "No results found" until
    // something was typed (TA, 2026-11-10). The same search (a method, a lambda over nothing that changed) is not
    // asked again.
    protected override Task OnUpdated() =>
        Asks && !UiAskedSearch.Same(Asked, _askedOf) && MayAskAgain() ? AnswerOutsideTheWalk(_question) : Task.CompletedTask;

    // How many times in a row another search is asked before one answer has stood. An answer stands once a render made
    // after it hands over the search it answered; a page that reads in steps — ids, then what they name — gets there in a
    // few. One that hands over another in every render (a filter by the time it is, a lambda over a render's own list)
    // never does: each answer draws the page, and the page asks the next question, a read of the database for each select
    // in every render, without end (TA, 2026-12-17).
    //
    // So between two renders from outside the page a select asks at most 1 + MostInARow questions — the first, and these —
    // whatever the other controls of the page do and however its answers and the renders interleave: every question it
    // asks is counted, and only an answer that stood takes the count back.
    private const int MostInARow = 5;

    private int _inARow;

    // How deep in its row of renders the one was that asked last (IRenderHandle.RendersInARow), and how
    // many answers are out: counted down on whatever thread one comes back.
    private int _askedIn;
    private int _unanswered;

    // Whether another search is asked at once. No: the select keeps the last answer until a render from outside the page's
    // own row — its reader's, an event's, a timer's — hands it another search, which is asked like the first.
    private bool MayAskAgain()
    {
        if (Depth == 0)
        {
            _inARow = 0;
            return true;
        }

        if (_inARow > MostInARow)
        {
            return false;
        }

        if (++_inARow <= MostInARow)
        {
            return true;
        }

        var page = LiveRenderContext.RenderOwner(out _)?.GetType().Name ?? nameof(Component);
        var select = Bound is { } bound ? UiAskedSearch.Written(bound) : Key?.ToString();
        RaskDiagnostics.Report(RaskLogLevel.Warning, "Rask.Ui", UiAskedSearch.AskedWithoutEnd(page, select, Choosing?.Differs));
        return false;
    }

    private int Depth => RenderHandle?.RendersInARow ?? 0;

    // The select is being drawn: a render after the one that asked, with every answer in and nothing else handed over
    // since, is the one its answer stands in. Not the render that asked, whose answer may come back before it gets here.
    private void AnswerStands()
    {
        if (_inARow > 0 && Volatile.Read(ref _unanswered) == 0 && Depth > _askedIn && UiAskedSearch.Same(Asked, _askedOf))
        {
            _inARow = 0;
        }
    }

    // A hook runs inside the walk, and a search answered at once (a SQLite read) builds its rows there too: filed under
    // the walk's parent by position, they were the instances its next render handed to another select's options, and
    // this list then held that select's values (TA, 2026-11-28). Built outside the walk, they are this select's alone.
    private Task AnswerOutsideTheWalk(string typed) => LiveRenderContext.OutsideTheWalk(() => AnswerAsync(typed));

    // Asks the page, and keeps the answer if no later question has been asked meanwhile. What is typed is trimmed: a
    // space typed after a word asks nothing new.
    private Task AnswerAsync(string typed) => Asks ? AnswerAsync(typed, Ask(typed)) : Task.CompletedTask;

    private async Task AnswerAsync(string typed, int asked)
    {
        // A later question took its place before this one was asked: nobody would look at the answer.
        if (Asked is not { } search || asked != _asked)
        {
            return;
        }

        var reading = Supersede();
        Interlocked.Increment(ref _unanswered);
        IEnumerable<Component?>? answer;
        try
        {
            // Resumed on the component's own context (docs/code-analysis.md): what follows writes the select's rows.
            answer = await ReadUnder(reading, () => search.Invoke(typed.Trim()));
        }
        catch (Exception) when (reading.IsCancellationRequested)
        {
            // Stopped for the question asked since, however the provider says so: that one's answer is the list.
            return;
        }
        finally
        {
            Interlocked.Decrement(ref _unanswered);
        }

        if (asked != _asked)
        {
            return;
        }

        _found = [.. (answer ?? []).Select(AsRow)];
        _answers++;
        FirstPage(asked, typed, _found.Length, answer);
    }

    // What the question asked last reads under, its further pages included. Never disposed: it has no timer and no wait
    // handle, and a read may still be coming back under one that was superseded.
    private CancellationTokenSource? _reading;

    // The question asked now reads alone: the read of the one before it is cancelled down to the database, so a select
    // whose reader types, or whose page hands over one search after another, holds one connection and not one a question.
    private CancellationTokenSource Supersede()
    {
        var reading = new CancellationTokenSource();
        Interlocked.Exchange(ref _reading, reading)?.Cancel();
        return reading;
    }

    // Asks under the question's own cancellation as well as that of the work asking — the component's life, the handler's
    // time —, which every read the search makes takes for its own (Ambient): no search has to be handed a token.
    private static async Task<IEnumerable<Component?>?> ReadUnder(CancellationTokenSource reading, Func<Task<IEnumerable<Component?>>?> ask)
    {
        using var both = CancellationTokenSource.CreateLinkedTokenSource(Ambient.CancellationToken, reading.Token);
        Task<IEnumerable<Component?>>? asking;
        using (Ambient.Enter(both.Token))
        {
            asking = ask();
        }

        return asking is null ? null : await asking.ConfigureAwait(false);
    }

    // Takes the question's place in line, at once: whatever is awaited before the answer is asked for, a later
    // question is later, and its answer is the one kept.
    private int Ask(string typed)
    {
        _question = typed;
        _askedOf = Asked;
        _askedIn = Depth;
        return ++_asked;
    }

    // A pillbox's options are its own parts: the select reads them as its options.
    private Component? AsRow(Component? row) => Pills is null ? row : UiPillboxParts.Translate(row);

    // The children the select draws: what the page wrote, with its options and groups replaced by the answer — the
    // picked options it left out first — where the first of them was written, or before a create row that came first.
    private IEnumerable<Component?>? Offered(IReadOnlyList<T> picked)
    {
        _keptCount = 0;
        if (!Asks)
        {
            return Written;
        }

        if (_found is not { } found)
        {
            RememberPicked(picked, Parts.Read(Written).Rows);
            return Written;
        }

        var foundRows = Parts.Read(found).Rows;
        RememberPicked(picked, [.. foundRows, .. Parts.Read(Written).Rows]);
        var kept = _remembered
            .Where(held => !foundRows.Exists(row => Same(row.Value, held.Value)))
            .Select(held => (Component?)held.Option)
            .ToArray();
        _keptCount = kept.Length;

        return Replaced(Written ?? [], [.. kept, .. found]);
    }

    private static IEnumerable<Component?> Replaced(IEnumerable<Component?> children, Component?[] rows)
    {
        var placed = false;
        foreach (var child in children)
        {
            var isRow = child is UiSelectOption or UiSelectGroup;
            if (!placed && (isRow || child is UiSelectOptionCreate))
            {
                placed = true;
                foreach (var row in rows)
                {
                    yield return row;
                }
            }

            if (!isRow)
            {
                yield return child;
            }
        }

        if (!placed)
        {
            foreach (var row in rows)
            {
                yield return row;
            }
        }
    }

    // Each picked value's option as this render offers it, or as a render before last drew it.
    private void RememberPicked(IReadOnlyList<T> picked, List<Row> rows)
    {
        var remembered = new List<(T, UiSelectOption)>(picked.Count);
        foreach (var value in picked)
        {
            if (rows.Find(row => Same(row.Value, value)) is { } row)
            {
                remembered.Add((value, row.Option));
            }
            else if (Array.FindIndex(_remembered, held => Same(held.Value, value)) is >= 0 and var at)
            {
                remembered.Add(_remembered[at]);
            }
        }

        _remembered = [.. remembered];
    }

    // How many rows answer the search: the picked ones it left out do not.
    private int Found(Parts parts) => parts.Rows.Count - _keptCount;
}
