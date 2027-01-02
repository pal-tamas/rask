using System.Globalization;
using Rask.Site.Frame;

namespace Rask.Site;

/// <summary>
///     A page of the docs whose text the publish has written. Where the app starts, the text stands in the page already and is left as it is, with whatever the reader
///     has marked in it; on a move from another page it is fetched (<see cref="PageTexts" />). Keyed by its address, for a text that stands is never drawn into.
/// </summary>
internal sealed partial class PublishedArticle(HttpClient http) : Component
{
    private PageTextParts? _parts;
    private bool _stands;
    private bool _failed;
    private bool _arrived;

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

    /// <summary>What stands under the text and is the app's own, if anything.</summary>
    public Component? Under { get; set; }

    private string TextId => "text-" + Address.Trim('/').Replace('/', '-');

    private string SectionsId => "sections-" + TextId;

    /// <inheritdoc />
    protected override async Task OnMount()
    {
        if (!PageTexts.AreFetched)
        {
            return;
        }

        _parts = PageTexts.Find(Address);
        _stands = _parts is null && PublishedPage.Has(TextId);
        if (_parts is null && !_stands)
        {
            _from = PublishedPage.ScrolledTo;
            await Fetch().ConfigureAwait(true);
        }
    }

    // What the publish wrote is kept as the reader starts: Back to this page then has it at once, and scrolls to where he was.
    /// <inheritdoc />
    protected override async Task OnFirstRender()
    {
        if (PageTexts.AreFetched && _stands && PublishedPage.Inside(TextId) is { } text && PublishedPage.Inside(SectionsId) is { } sections)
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
            if (PublishedPage.ScrolledTo == 0)
            {
                PublishedPage.GoToSection();
            }
        }
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        DocArticle.Title(Title).Lead(Lead).Address(Address).Link(SiteRoutes.Of).Before(Before).After(After)
            .Sections(Written is { } drawn
                ? Part(SectionsId, PageTexts.Sections(DocSections.Headings(drawn.Headings).Address(Address).Link(SiteRoutes.Of)))
                : Part(SectionsId, _parts?.Sections))[
            Text(),
            Under];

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
            return Part(TextId, PageTexts.Text(written.Text));
        }

        return _failed ? NotCome() : Part(TextId, _parts?.Text) ?? Coming();
    }

    private HTMLDivElement Coming() =>
        Div.Key("coming").Aria("busy", "true").Style(string.Create(CultureInfo.InvariantCulture, $"min-height:calc(100svh + {_from}px)"));

    private Component NotCome() =>
        Div.Key("not-come").Class("flex min-h-[60svh] flex-col items-start gap-4").Role("alert")[
            P["The text of this page did not come. You may be offline."],
            Ui.Button.Outline.OnClick(Fetch)["Try again"]];

    private async Task Fetch()
    {
        _failed = false;
        try
        {
            _parts = await PageTexts.Fetch(http, Address).ConfigureAwait(true);
            _arrived = true;
        }
        catch (Exception refused) when (refused is HttpRequestException or TaskCanceledException)
        {
            _failed = true;
        }
    }
}
