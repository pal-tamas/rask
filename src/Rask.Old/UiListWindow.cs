namespace Rask.Old;

/// <summary>
///     When a drawn list of options is windowed, and the measures its window is drawn by (<c>Ui.Select</c>'s listbox and
///     combobox, <c>Ui.Pillbox</c>).
/// </summary>
internal static class UiListWindow
{
    /// <summary>
    ///     A list of more options than this draws only the rows its scroll shows. Every example on Flux's pages has fewer,
    ///     and is drawn whole, as Flux draws it; a list of the rows of a table (1098 vehicles, 873 drivers) has more.
    /// </summary>
    internal const int Above = 100;

    /// <summary>A row's height in pixels: <see cref="UiListboxLook.Option" />'s padding and one line of words.</summary>
    internal const int Row = 32;

    /// <summary>A row with a line under its words (<see cref="UiListboxLook.OptionTall" />): two lines and their gap.</summary>
    internal const int TallRow = 60;

    /// <summary>The list's height before the browser has said it: the popup's twenty rem.</summary>
    internal const int Height = 320;

    /// <summary>How many rows past either edge of the box are drawn as well, so a scroll or a key finds them there.</summary>
    internal const int Overscan = 10;

    /// <summary>
    ///     How many rows a paging <c>.Choices(find, held:)</c> asks for at a time. The box shows ten rows (twenty rem of
    ///     <see cref="Row" />) and draws <see cref="Overscan" /> more past either edge, so the window is thirty rows; a page
    ///     is five boxes of rows, and the next one is asked for once the window reaches the last row already here — ten rows
    ///     before the reader does, a box's worth of scrolling for the answer to arrive in.
    /// </summary>
    internal const int Page = 50;

    /// <summary>
    ///     The most rows one question of a paging <c>.Choices(…)</c> asks for: a reader who drags the scrollbar of a source
    ///     that says how many rows it has (<see cref="Ui.ChoiceRows{T}" />) far past the rows found is answered with every
    ///     row up to there, so many at a time.
    /// </summary>
    internal const int MostAsked = 1000;

    /// <summary>
    ///     The most rows past those found a source's count (<see cref="Ui.ChoiceRows{T}" />) makes the list long: so many
    ///     rows of <see cref="TallRow" /> are 15 million pixels, under the tallest box a browser draws (about 17.9 million in
    ///     Firefox), and the spacers' sum stays far inside an <see cref="int" />. A count past it is scrolled on through as
    ///     a source's that does not say.
    /// </summary>
    internal const int MostCounted = 250_000;

    /// <summary>The most letters type-ahead looks for: more is no reader typing.</summary>
    internal const int MaxTyped = 64;

    /// <summary>
    ///     What a windowed row says whole, on hover, of the lines it cuts short: its words, and the line under them on a
    ///     line of its own.
    /// </summary>
    /// <param name="option">The row's option.</param>
    /// <returns>The row's <c>title</c>.</returns>
    internal static string TitleOf(UiSelectOption option) =>
        option.Description is { } description ? option.Text + "\n" + description : option.Text;
}
