using Rask.Core.Live;
using Rask.Core.Virtualization;

namespace Rask;

// A long list draws the rows its scroll shows, a few more on either side, and two spacers that keep the box as tall as the whole list. Every row is as
// tall as the next, so where a row is follows from its place alone. The browser goes on walking the rows with its keys and scrolls the window along
// (rask-list.ts, data-rask-list-window); what it cannot do with rows it does not have is done here: narrowing, and type-ahead.
internal sealed partial class Picker
{
    private readonly VirtualScroll _scroll = new();

    // Windowed once the rows outnumbered ListWindow.Above, and from then on: a list that changed shape under a search would close.
    private bool _windowed;

    // What the rows on offer were drawn for, and how many times that has changed: a new set starts at the top, and the browser hears so.
    private string? _shownFor;
    private int _generation;
    private int _answers;

    // The row type-ahead last found in an open list, and the question it answers.
    private int _soughtSeq;
    private int _soughtAt = -1;

    // How tall a row is: the browser's box is as tall as all of them.
    private int _row = ListWindow.Row;

    // Every row of a windowed list is as tall as the next: once one has a second line, all have the room for it.
    private bool _tall;

    private int LeastRow => _tall ? ListWindow.Row + ListWindow.Detail : ListWindow.Row;

    private string RowHeight => _tall ? "(var(--list-row-height) + 1rem)" : "var(--list-row-height)";

    internal bool Windowed => _windowed;

    /// <summary>Whether a long list held whole is narrowed here, the browser not having its rows.</summary>
    private bool NarrowsItself => _windowed && !Asks && IsTyped;

    // Rows drawn by the page are as tall as it draws them, and are drawn whole.
    private void DecideWindow(IReadOnlyList<PickRow> rows)
    {
        _windowed = _windowed || Asks || (rows.Count > ListWindow.Above && rows.All(static row => row.Written is null));
        if (_windowed && !_tall && rows.Any(static row => row.IsTall))
        {
            _tall = true;
            _row += ListWindow.Detail;
        }
    }

    private IReadOnlyList<PickRow> Shown(IReadOnlyList<PickRow> rows)
    {
        if (!_windowed)
        {
            return rows;
        }

        var needle = NarrowsItself ? ListSearch.Fold(_heard) : string.Empty;
        var drawnFor = needle + "\n" + _answers.ToString(CultureInfo.InvariantCulture);
        if (!string.Equals(drawnFor, _shownFor, StringComparison.Ordinal))
        {
            _shownFor = drawnFor;
            _generation++;
            _scroll.Reset();
        }

        return needle.Length == 0 ? rows : [.. rows.Where(row => ListSearch.Finds(row, needle))];
    }

    private VirtualWindow? WindowOf(int shown) => _windowed ? _scroll.Window(_row, ListWindow.Overscan, shown + _left, ListWindow.Height) : null;

    internal Task Scrolled(Rask.Core.Event e)
    {
        _scroll.Read(e);
        if (e.Target is { ScrollHeight: > 0 } box && _view is { } view && Counted(view) > ListWindow.Above)
        {
            _row = Math.Clamp((int)Math.Round(box.ScrollHeight / (double)Counted(view)), LeastRow, ListWindow.TallestRow);
        }

        return Asks ? NextPages() : Task.CompletedTask;
    }

    /// <summary>How many rows there are, those not found yet included.</summary>
    internal int Counted(PickerView view) => view.Rows.Count + _left;

    /// <summary>What the browser reads a windowed list by: how tall a row is, which set these are and how many; where the chosen one is; the row type-ahead found.</summary>
    internal (string, string?)[] WindowMarks(PickerView view) => !_windowed ? [] :
    [
        ("rask-list-window", string.Create(CultureInfo.InvariantCulture, $"{_row} {_generation} {Counted(view)}")),
        Pairs.When(view.PickedAt >= 0, "rask-list-picked", view.PickedAt.ToString(CultureInfo.InvariantCulture)),
        Pairs.When(_soughtSeq > 0, "rask-list-sought", string.Create(CultureInfo.InvariantCulture, $"{_soughtSeq} {_soughtAt}")),
    ];

    // What type-ahead tells the page: a field the browser writes the letters into, once the row they land on may not be drawn.
    private HTMLInputElement<string>? SeekField(PickerView view) =>
        view.Window is null || IsTyped || LiveRenderContext.CurrentSync is not { } live
            ? null
            : Input.Key("seek").Value(string.Empty).Type(InputType.Hidden).Data(("rask-list-seek", null), ("rask-unguarded", ""), ("rask-on-input", live.RegisterHandler((Func<string, Task>)Seek)));

    // "<question>\n<1 open, 0 shut>\n<the cursor's row, or -1>\n<the letters so far>\n<the last of them>". In an open list the window moves to the row
    // they land on and the browser lights it; in a shut one it is picked, as a native select's is.
    private Task Seek(string said)
    {
        var parts = said.Split('\n');
        if (_view is not { } view
            || parts.Length != 5
            || parts[3].Length > ListWindow.MaxTyped
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var seq)
            || !int.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var cursor))
        {
            return Task.CompletedTask;
        }

        var open = string.Equals(parts[1], "1", StringComparison.Ordinal);
        string?[] texts = [.. view.Rows.Select(static row => row.Off ? null : row.Text)];
        var hit = ListSearch.TypeAhead(parts[3], parts[4], Math.Clamp(open ? cursor : view.PickedAt, -1, view.Rows.Count - 1), texts);
        if (hit < 0)
        {
            return Task.CompletedTask;
        }

        if (!open)
        {
            return Picked(view.Rows[hit].Value);
        }

        (_soughtSeq, _soughtAt) = (seq, hit);
        _scroll.Reveal(hit, _row, ListWindow.Height);
        return Task.CompletedTask;
    }
}
