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

    // How often another search is asked in renders each made for an answer to the one before. A page that reads in steps —
    // ids, then what they name — hands over another search a few times on its way; one that does it in every render (a
    // filter by the time it is, a lambda over a render's own list) would have its answer ask the next question, a read of
    // the database for each select in every render, without end (TA, 2026-12-17).
    private const int MostInARow = 5;

    // How deep in its row the render was that last handed over another search, and how many deeper ones have in a row.
    private int _askedAfter;
    private int _inARow;

    // How many questions are out, and whether another search was handed over meanwhile and is asked once they are back.
    private int _unanswered;
    private bool _askAgain;

    // Whether another search is asked at once. Not while a question is out and this render is no deeper than the one that
    // asked it: it was made for another control's answer, and two that asked at each such render would double the renders
    // at every step. And not past MostInARow: the select keeps the last answer until a render from outside the row — its
    // reader's, an event's, a timer's — hands it another search, which is asked like the first.
    private bool MayAskAgain()
    {
        var renders = RenderHandle?.RendersInARow ?? 0;
        if (renders == 0)
        {
            (_askedAfter, _inARow, _askAgain) = (0, 0, false);
            return true;
        }

        if (renders <= _askedAfter)
        {
            _askAgain = _unanswered > 0;
            return !_askAgain && _inARow <= MostInARow;
        }

        _askedAfter = renders;
        _askAgain = false;
        if (++_inARow == MostInARow + 1)
        {
            var page = LiveRenderContext.RenderOwner(out _)?.GetType().Name ?? nameof(Component);
            var select = Bound is { } bound ? UiAskedSearch.Written(bound) : Key?.ToString();
            RaskDiagnostics.Report(RaskLogLevel.Warning, "Rask.Ui", UiAskedSearch.AskedWithoutEnd(page, select, Choosing?.Differs));
        }

        return _inARow <= MostInARow;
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
        if (Asked is not { } search)
        {
            return;
        }

        _unanswered++;
        IEnumerable<Component?>? answer;
        try
        {
            // Resumed on the component's own context (docs/code-analysis.md): what follows writes the select's rows.
            answer = search.Invoke(typed.Trim()) is { } pending ? await pending : null;
        }
        finally
        {
            _unanswered--;
        }

        if (asked == _asked)
        {
            _found = [.. (answer ?? []).Select(AsRow)];
            _answers++;
            FirstPage(asked, typed, _found.Length, answer);
        }

        if (_askAgain && _unanswered == 0)
        {
            _askAgain = false;
            if (!UiAskedSearch.Same(Asked, _askedOf) && _inARow <= MostInARow)
            {
                await AnswerAsync(_question);
            }
        }
    }

    // Takes the question's place in line, at once: whatever is awaited before the answer is asked for, a later
    // question is later, and its answer is the one kept.
    private int Ask(string typed)
    {
        _question = typed;
        _askedOf = Asked;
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
