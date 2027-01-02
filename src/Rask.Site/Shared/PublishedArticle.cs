using System.Globalization;
using Rask.Site.Frame;

namespace Rask.Site;

/// <summary>
///     A page of the docs whose text the publish has written. Where the app starts, the text stands in the page already and is left as it is, with whatever the reader
///     has marked in it; on a move from another page it is fetched (<see cref="PageTexts" />). Keyed by its address, for a text that stands is never drawn into.
/// </summary>
internal sealed partial class PublishedArticle : Component
{
    private string? _text;
    private string? _sections;
    private bool _stands;
    private bool _failed;
    private bool _arrived;
    private readonly ElementRef<HTMLDivElement> _whole = new();

    // How far down the reader was when he came: Back puts him there before the text has come, so the page keeps its height until then.
    private double _from;

    /// <summary>The page's name.</summary>
    public required string Title { get; set; }

    /// <summary>What it is, in one sentence.</summary>
    public required string Lead { get; set; }

    /// <summary>Its address.</summary>
    public required string Address { get; set; }

    /// <summary>The page before this one, if any.</summary>
    public SiteLink? Before { get; set; }

    /// <summary>The page after this one, if any.</summary>
    public SiteLink? After { get; set; }

    /// <summary>The text and its sections where the app draws them itself; unset where they are fetched.</summary>
    public (Component Text, IReadOnlyList<SiteHeading> Headings)? Written { get; set; }

    /// <summary>
    ///     A page with live examples between its text: what it is made of, its text in <see cref="PagePiece" />s. Drawn once the pieces are there, so that the
    ///     page comes whole. Unset for a text in one.
    /// </summary>
    public Component? Layout { get; set; }

    /// <summary>The sections of a page with a <see cref="Layout" />, where the app draws its text itself; unset where it is fetched.</summary>
    public IReadOnlyList<SiteHeading>? Headings { get; set; }

    /// <summary>Whether the page sets its text itself, and it is not styled here.</summary>
    public bool? Plain { get; set; }

    /// <summary>What stands under the text and is the app's own, if anything.</summary>
    public Component? Under { get; set; }

    private string TextId => PageTexts.TextId(Address);

    private string SectionsId => PageTexts.SectionsId(Address);

    /// <inheritdoc />
    protected override async Task OnMount()
    {
        if (!PageTexts.AreFetched)
        {
            return;
        }

        Take();
        _stands = _sections is null && PublishedPage.Has(SectionsId);
        if (_sections is null && !_stands)
        {
            _from = PublishedPage.ScrolledTo;
            await Fetch().ConfigureAwait(true);
        }
    }

    // What is known of the page already.
    private void Take() =>
        (_text, _sections) = Layout is null ? (PageTexts.Find(Address)?.Text, PageTexts.Find(Address)?.Sections) : (null, PageTexts.FindPieces(Address)?.Sections);

    // What the publish wrote is kept as the reader starts: Back to this page then has it at once, and scrolls to where he was.
    /// <inheritdoc />
    protected override async Task OnFirstRender()
    {
        if (!PageTexts.AreFetched || !_stands || PublishedPage.Inside(SectionsId) is not { } sections)
        {
            return;
        }

        if (Layout is not null)
        {
            PageTexts.KeepPieces(Address, new PagePieces(PublishedPage.InsideAll(PageTexts.PieceId(Address, "")), sections));
        }
        else if (PublishedPage.Inside(TextId) is { } text)
        {
            PageTexts.Keep(Address, new PageTextParts(text, sections));
        }
    }

    // The link that led here may name a section, which was not there to scroll to as the page came.
    /// <inheritdoc />
    protected override async Task OnRendered()
    {
        if (PageTexts.AreFetched && _arrived)
        {
            _arrived = false;
            // An answer through a reference comes once the frame it was asked in is in the page; the text is not there before.
            try
            {
                await _whole.CheckVisibility().ConfigureAwait(true);
            }
            catch (Microsoft.JSInterop.JSException)
            {
                return; // The reader has gone on to another page, and this one's element with him.
            }

            if (PublishedPage.ScrolledTo == 0)
            {
                PublishedPage.GoToSection();
            }
        }
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        DocArticle.Title(Title).Lead(Lead).Address(Address).Link(SiteRoutes.Of).Before(Before).After(After).Plain(Plain).Sections(Sections())[
            _stands || !PageTexts.AreFetched ? Text() : Div.Key("fetched").Class("contents").Ref(_whole)[Text()],
            Under];

    private Component? Sections() =>
        (Written?.Headings ?? Headings) is { } headings
            ? Part(SectionsId, DocSections.Headings(headings).Address(Address).Link(SiteRoutes.Of))
            : Part(SectionsId, _sections);

    // Opaque: the app's frames leave what is in it alone.
    private static Component Part(string id, Component? inside) => Div.Key(id).Id(id).Data("rask-opaque", "")[inside];

    private Component? Part(string id, string? html)
    {
        if (html is not null)
        {
            return Part(id, Raw.Value(html));
        }

        return _stands ? Part(id, inside: null) : null;
    }

    private Component Text()
    {
        if (Written is { } written)
        {
            return Part(TextId, written.Text);
        }

        if (_failed)
        {
            return NotCome();
        }

        if (Layout is { } layout)
        {
            return !PageTexts.AreFetched || _stands || _sections is not null ? Div.Key("pieces").Class("contents")[layout] : Coming();
        }

        return Part(TextId, _text) ?? Coming();
    }

    private HTMLDivElement Coming() =>
        Div.Key("coming").Aria("busy", "true").Style(string.Create(CultureInfo.InvariantCulture, $"min-height:calc(100svh + {_from}px)"));

    private Component NotCome() =>
        Div.Key("not-come").Class("flex min-h-[60svh] flex-col items-start gap-4").Role("alert")[
            P["The text of this page did not come. You may be offline."],
            Ui.Button.Outline.OnClick(Fetch)["Try again"]];

    private async Task Fetch()
    {
        if (!PageTexts.AreFetched)
        {
            return;
        }

        _failed = false;
        try
        {
            _ = Layout is null ? (object)await PageTexts.Fetch(PublishedPage.Get, Address).ConfigureAwait(true) : await PageTexts.FetchPieces(PublishedPage.Get, Address).ConfigureAwait(true);
            Take();
            _arrived = true;
        }
        catch (IOException)
        {
            _failed = true;
        }
    }
}
