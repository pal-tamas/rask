namespace Rask;

/// <summary>A yes or no the browser changes by itself and the page may change too, kept so that a late answer never undoes the reader's next press.</summary>
/// <remarks>What it says is a turn and a word. The turn moves only when the page changed it; the answer to the reader's own press keeps the turn, and the browser passes over it.</remarks>
internal sealed class BrowserState
{
    private bool? _told;
    private bool? _drawn;
    private int _turn;

    /// <summary>The browser says it is <paramref name="on" /> now.</summary>
    internal void Told(bool on) => _told = on;

    /// <summary>What is drawn for the browser to read.</summary>
    internal string Says(bool on, string yes, string no)
    {
        if ((_told ?? _drawn) is { } browser && browser != on)
        {
            _turn++;
        }

        (_told, _drawn) = (null, on);
        return string.Create(CultureInfo.InvariantCulture, $"{_turn} {(on ? yes : no)}");
    }
}
