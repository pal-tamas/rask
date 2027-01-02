using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rask.Core.Querying;

namespace Rask;

// A list whose rows are asked for: it asks for "" when it mounts, so it opens on the first page, then for what was typed once typing pauses. An answer
// to a question asked before the last one is dropped.
internal sealed partial class Picker
{
    // How many times in a row another search is asked before one answer has stood. An answer stands once a render made after it hands over the search
    // it answered; a page that reads in steps (ids, then what they name) gets there in a few. One that hands over another in every render (a filter by
    // the time it is) never does: each answer draws the page, and the page asks the next question, without end. So between two renders from outside
    // the page a list asks at most 1 + MostInARow questions, and only an answer that stood takes the count back.
    private const int MostInARow = 5;

    // The rows the last answer brought, the first _outside of them chosen rows its page did not hold; null until one has come.
    private PickRow[]? _found;
    private int _outside;

    // The rows of the answers held, as the last answer named them, archived ones included.
    private PickRow[] _named = [];

    // The values the last answer was asked to name.
    private IReadOnlyList<object?> _askedFor = [];

    // Which question was asked last, what it asked, and of which search.
    private int _asked;
    private string _question = string.Empty;
    private object? _askedOf;

    // What the page last heard of the search: a pause that ends on the same text asks nothing again.
    private string _heard = string.Empty;

    private int _inARow;
    private int _askedIn;
    private int _unanswered;

    // What the question asked last reads under, its further pages included. Never disposed: it has no timer and no wait handle, and a read may still be
    // coming back under one that was superseded.
    private CancellationTokenSource? _reading;

    /// <summary>Whether the rows are asked for, not held.</summary>
    internal bool Asks => Ask.Items is { Whole: null };

    /// <summary>Whether nothing was found yet because the first answer is still on its way.</summary>
    internal bool AwaitsFirstAnswer => Asks && _found is null;

    private int Depth => RenderHandle?.RendersInARow ?? 0;

    /// <inheritdoc />
    // A server page waits for it, so the first HTML already carries the rows and the chosen one's name.
    // In a panel that is shut it asks nothing: nobody sees the rows, and most who open the page never do (OpensField).
    protected override Task OnMount() => Asks && !ModalScope.InsideAShutOne ? AnswerOutsideTheWalk(string.Empty) : Task.CompletedTask;

    /// <inheritdoc />
    // A search handed over in a later render is asked again what the last one was asked: the page may have read since what its rows are filtered by.
    // One that has asked nothing yet asks as the page opens the panel itself.
    protected override Task OnUpdated()
    {
        if (HasAskedNothing)
        {
            return OnMount();
        }

        return Asks && !Equals(Ask.Items!.Question, _askedOf) && MayAskAgain() ? AnswerOutsideTheWalk(_question) : Task.CompletedTask;
    }

    private bool HasAskedNothing => _asked == 0;

    // The last change there had been as the rows were asked for: a save since leaves them old.
    private long _readAt;

    // What the browser writes in as the list is opened (rask-hooks/list.ts). While the first rows wait for the panel around the picker it is written in once that
    // is open, and they are asked for then.
    private HTMLInputElement<string>? OpensField()
    {
        if (!Asks || LiveRenderContext.CurrentSync is not { } live)
        {
            return null;
        }

        var waits = HasAskedNothing ? "rask-list-shut" : "rask-list-opens";
        return Input.Key("opens").Value(string.Empty).Type(InputType.Hidden).Data((waits, null), ("rask-unguarded", ""), ("rask-on-input", live.RegisterHandler((Func<string, Task>)Opened)));
    }

    // Rows a save has left old are read again as the list is opened, and by nobody who doesn't open it; the ones there stand until then.
    private Task Opened(string said)
    {
        if (!Asks)
        {
            return Task.CompletedTask;
        }

        if (HasAskedNothing)
        {
            return Answer(string.Empty, Asking(string.Empty));
        }

        return _answered == _asked && LastSaves.Any(Ask.Items!.Tables, _readAt) ? Answer(_question, Asking(_question), again: true) : Task.CompletedTask;
    }

    /// <summary>What the list's input tells the page.</summary>
    internal Dictionary<string, string?> HearingMarks() => SearchPause.Marks(Asks, NarrowsItself, Hear);

    private async Task Hear(string text)
    {
        // An input that says its answer again once the list has shut is told so: words that name the answer are no search.
        var words = !HasButton && !Ask.Many && _view?.Faces is [var face, ..] && string.Equals(face.Text, text, StringComparison.Ordinal) ? string.Empty : text;
        if (string.Equals(words, _heard, StringComparison.Ordinal))
        {
            return;
        }

        _heard = words;
        if (Asks)
        {
            await Answer(words, Asking(words));
        }
    }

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

        var differs = (Ask.Items!.Question as IComparedQuestion)?.DiffersFrom(_askedOf);
        RaskDiagnostics.Report(
            RaskLogLevel.Warning,
            "Rask.Ui",
            $"{LiveRenderContext.RenderOwner(out _)?.GetType().Name ?? nameof(Component)}'s combobox {(Ask.Bound is { } bound ? "of " + Written(bound) : "of a value")} was handed another "
            + $"search by every render its own answer made{(differs is null ? string.Empty : $" ({differs} is another every time)")}, so it keeps the answer it has and asks again "
            + "once its reader or an event changes the page. Hand it a search that asks the same thing while nothing has changed: keep a moment, a list or an object the filter "
            + "reads in a field, instead of making it in Render.");
        return false;
    }

    // The member it is bound to, as the page wrote it: row.DriverId.
    private static string Written(LambdaExpression bind)
    {
        List<string> names = [];
        var at = bind.Body is UnaryExpression { NodeType: ExpressionType.Convert } cast ? cast.Operand : bind.Body;
        while (at is MemberExpression member)
        {
            if (!member.Member.Name.StartsWith('<')) // a closure keeps `this` in a field of the compiler's own
            {
                names.Insert(0, member.Member.Name);
            }

            at = member.Expression;
        }

        return names.Count == 0 ? bind.Body.ToString() : string.Join('.', names);
    }

    // A render after the one that asked, with every answer in and nothing else handed over since, is the one its answer stands in.
    private void AnswerStands()
    {
        if (_inARow > 0 && Volatile.Read(ref _unanswered) == 0 && Depth > _askedIn && Equals(Ask.Items?.Question, _askedOf))
        {
            _inARow = 0;
        }
    }

    // A hook runs inside the walk; what a search answered at once builds is not the walk's.
    private Task AnswerOutsideTheWalk(string typed) => LiveRenderContext.OutsideTheWalk(() => Answer(typed, Asking(typed)));

    // Takes the question's place in line at once: whatever is awaited before the answer, a later question is later, and its answer is the one kept.
    private int Asking(string typed)
    {
        _question = typed;
        _askedOf = Ask.Items!.Question;
        _askedIn = Depth;
        return ++_asked;
    }

    // `again`: the same rows as they are now, as many as there were, and the list stays where it is.
    private async Task Answer(string typed, int asked, bool again = false)
    {
        if (Ask.Items is not { } items || asked != _asked)
        {
            return;
        }

        var reading = Supersede();
        Interlocked.Increment(ref _unanswered);
        OfferedPage page;
        var held = Ask.Current();
        LastSaves.Keep(items.Tables);
        _readAt = QueryChanges.Latest;
        var take = again ? Math.Clamp(_brought, ListWindow.Page, ListWindow.MostAsked) : ListWindow.Page;
        try
        {
            page = await ReadUnder(reading, () => items.Page(typed.Trim(), 0, take, held));
        }
        catch (Exception) when (reading.IsCancellationRequested)
        {
            return; // stopped for the question asked since: that one's answer is the list
        }
        finally
        {
            Interlocked.Decrement(ref _unanswered);
        }

        if (asked != _asked)
        {
            return;
        }

        PickRow[] outside = typed.Trim().Length > 0 ? [] : [.. page.Held.Where(named => !page.Rows.Any(row => Equals(row.Value, named.Value)))];
        _askedFor = held;
        // The row that chooses nothing stays the first.
        var first = page.Rows is [{ Value: null }, ..] ? 1 : 0;
        (_named, _outside, _found) = (page.Held, first + outside.Length, [.. page.Rows[..first], .. outside, .. page.Rows[first..]]);
        _answers += again ? 0 : 1;
        _answered = asked;
        _brought = 0;
        TakeLeft(page.Total, page.Rows.Length);
    }

    // The question asked now reads alone: the read of the one before it is cancelled down to the database.
    private CancellationTokenSource Supersede()
    {
        var reading = new CancellationTokenSource();
        Interlocked.Exchange(ref _reading, reading)?.Cancel();
        return reading;
    }

    // Asks under the question's own cancellation as well as that of the work asking, which every read the search makes takes for its own (Ambient).
    private static async Task<OfferedPage> ReadUnder(CancellationTokenSource reading, Func<Task<OfferedPage>> ask)
    {
        using var both = CancellationTokenSource.CreateLinkedTokenSource(Ambient.CancellationToken, reading.Token);
        Task<OfferedPage> asking;
        using (Ambient.Enter(both.Token))
        {
            asking = ask();
        }

        return await asking.ConfigureAwait(false);
    }
}
