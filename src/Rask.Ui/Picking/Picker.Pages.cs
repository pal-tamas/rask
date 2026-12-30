namespace Rask;

// The list goes on as the reader scrolls. It is as long as the source says from its first page, so the scrollbar is the whole list's and stays still as
// pages arrive; the rows not found yet are the spacer after the window. A reader who drags it far is answered with one question for every row up to
// where the box shows, at most ListWindow.MostAsked rows each. A page answers the words the rows on offer were found for, and is dropped when something
// else has been asked since.
internal sealed partial class Picker
{
    // How many rows the source has answered so far, how many it has past them, and which question they answer.
    private int _brought;
    private int _left;
    private int _answered;
    private bool _paging;

    private void TakeLeft(int total, int brought)
    {
        _brought += brought;
        _left = brought == 0 ? 0 : Math.Clamp(total - _brought, 0, ListWindow.MostCounted);
    }

    private async Task NextPages()
    {
        if (_paging)
        {
            return; // one at a time
        }

        _paging = true;
        try
        {
            while (NextTake() is { } take && await NextPage(take))
            {
                // The reader's scroll, heard meanwhile, may still reach past the rows a page brought.
            }
        }
        finally
        {
            _paging = false;
        }
    }

    // How many rows the next page asks for: those up to where the window reaches, in whole pages; null while it stays clear of the rows not found yet.
    private int? NextTake()
    {
        if (_left == 0 || _answered != _asked || _found is not { } found || _view is not { } view)
        {
            return null;
        }

        var offered = view.Rows.Count + found.Length - view.Found;
        var end = _scroll.Window(ListWindow.Row, ListWindow.Overscan, offered + _left, ListWindow.Height).End;
        return end < offered ? null : Math.Clamp((end - offered + ListWindow.Page - 1) / ListWindow.Page * ListWindow.Page, ListWindow.Page, ListWindow.MostAsked);
    }

    private async Task<bool> NextPage(int take)
    {
        if (Ask.Items is not { } items || _found is not { } found)
        {
            return false;
        }

        var (asked, reading, skip) = (_asked, _reading ?? Supersede(), _brought);
        OfferedPage page;
        try
        {
            page = await ReadUnder(reading, () => items.Page(_question.Trim(), skip, take, []));
        }
        catch (Exception) when (reading.IsCancellationRequested)
        {
            return false; // another question was asked meanwhile: its answer replaces these rows
        }

        if (asked != _asked || _found is not { } now || now.Length != found.Length)
        {
            return false;
        }

        // A chosen row put before the first page is not said twice.
        _found = [.. now, .. page.Rows.Where(row => !now.Take(_outside).Any(first => Equals(first.Value, row.Value)))];
        TakeLeft(page.Total, page.Rows.Length);
        return true;
    }
}
