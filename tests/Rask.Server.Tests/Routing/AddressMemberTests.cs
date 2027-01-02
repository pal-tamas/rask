using System.Net.WebSockets;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Live;
using Rask.Core.Routing;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.Tests.Routing;

/// <summary>A page's <c>[QueryParam]</c> member is the address: what a handler or a control writes into it moves the address.</summary>
public sealed class AddressMemberTests
{
    [Fact]
    public async Task What_a_handler_writes_into_the_members_moves_the_address_once_in_place_of_the_entry()
    {
        await using var page = await Shown.At("/boxes?name=pine&page=3");

        var frames = await page.Click("oak");

        Assert.Equal(["/boxes?name=oak&page=3&size=large"], frames.Select(LiveFrames.HistoryUrl).OfType<string>());
        Assert.Contains("\"action\":\"replace\"", Assert.Single(frames, static f => LiveFrames.HistoryUrl(f) is not null), StringComparison.Ordinal);
        Assert.Equal("oak 3 Large open ", page.Says());
    }

    [Theory]
    [InlineData("clear", "/boxes", " 1 Small open ")] // null, the page it starts on and its own default: none is written
    [InlineData("blank", "/boxes?page=3", " 3 Small open ")] // a text of blanks is none
    [InlineData("padded", "/boxes?name=red%20oak&page=3", "red oak 3 Small open ")] // blanks around it are not part of it
    [InlineData("shut", "/boxes?name=pine&page=3&open=false", "pine 3 Small shut ")] // a yes by default says its no
    [InlineData("marks", "/boxes?name=pine&page=3&marks[]=a&marks[]=b", "pine 3 Small open a,b")]
    public async Task A_value_is_written_as_a_link_would_write_it_and_a_default_is_left_out(string button, string address, string says)
    {
        await using var page = await Shown.At("/boxes?name=pine&page=3");

        var frames = await page.Click(button);

        Assert.Equal(address, Uri.UnescapeDataString(Assert.Single(frames.Select(LiveFrames.HistoryUrl).OfType<string>())).Replace("red oak", "red%20oak", StringComparison.Ordinal));
        Assert.Equal(says, page.Says());
    }

    [Fact]
    public async Task A_member_written_with_what_it_holds_moves_nothing()
    {
        await using var page = await Shown.At("/boxes?name=pine&page=3");

        var frames = await page.Click("same");

        Assert.DoesNotContain(frames, static f => LiveFrames.HistoryUrl(f) is not null);
    }

    [Fact]
    public async Task An_address_the_handler_names_itself_is_the_whole_of_it()
    {
        await using var page = await Shown.At("/boxes?name=pine&page=3");

        var frames = await page.Click("elsewhere");

        Assert.Equal(["/boxes?page=9"], frames.Select(LiveFrames.HistoryUrl).OfType<string>());
        Assert.Equal(" 9 Small open ", page.Says());
    }

    // `bool Shut { get => !Open; set => Open = !value; }`: what the box writes is the address, so it is heard at once.
    [Fact]
    public async Task A_control_over_a_member_that_turns_one_round_is_heard_as_it_is_chosen()
    {
        await using var page = await Shown.At("/turned?open=false");

        Assert.DoesNotContain("data-rask-bind-on", page.Tag("shut"), StringComparison.Ordinal);
        Assert.Contains("data-rask-bind-on=\"action\"", page.Tag("own"), StringComparison.Ordinal);
        var frames = await page.Send("shut", "change", "false");

        Assert.Equal(["/turned"], frames.Select(LiveFrames.HistoryUrl).OfType<string>());
    }

    // The page is drawn again while its handler waits: what the handler wrote before stands, and the address follows once.
    [Fact]
    public async Task What_a_handler_wrote_before_it_waited_is_still_there_when_the_page_is_drawn_meanwhile()
    {
        await using var page = await Shown.At("/boxes?name=pine&page=3");

        var frames = await page.Click("slow");

        Assert.Equal(["/boxes?name=ash&page=4"], frames.Select(LiveFrames.HistoryUrl).OfType<string>());
        Assert.Equal("ash 4 Small open ", page.Says());
    }

    [Fact]
    public async Task A_link_moves_the_members_and_a_later_write_starts_from_there()
    {
        await using var page = await Shown.At("/boxes?name=pine&page=3");

        await page.Navigate("/boxes", "?name=elm");
        var frames = await page.Click("large");

        Assert.Equal(["/boxes?name=elm&size=large"], frames.Select(LiveFrames.HistoryUrl).OfType<string>());
    }

    // The page's lists say by themselves which member pages them: what Paginate and Skip are handed.
    [Theory]
    [InlineData("filter", "/crates?filter=oak&otherPage=4")] // the list read under it starts over, the other keeps its place
    [InlineData("both", "/crates?page=2&otherPage=4&filter=oak")] // the code said which page itself
    [InlineData("edit", "/crates?page=3&otherPage=4&edit=7")] // no list reads it
    [InlineData("other-filter", "/crates?page=3&otherFilter=ash")] // paged by Skip, through a member of the page's own
    [InlineData("turn", "/crates?page=5&otherPage=4")]
    public async Task A_filter_takes_the_list_read_under_it_back_to_its_first_page_and_no_other(string button, string address)
    {
        await using var page = await Shown.At("/crates?page=3&otherPage=4");

        var frames = await page.Click(button);

        Assert.Equal(address, Assert.Single(frames.Select(LiveFrames.HistoryUrl).OfType<string>()));
    }

    // Bound to a member of the address, a control speaks as it is used, with no word of its own for it.
    [Theory]
    [InlineData("name", "input", "elm", "/shelves?name=elm")]
    [InlineData("name", "input", "  elm ", "/shelves?name=elm")]
    [InlineData("notes", "input", "wet", "/shelves?notes=wet")]
    [InlineData("least", "input", "4", "/shelves?least=4")]
    [InlineData("size", "change", "Large", "/shelves?size=large")]
    [InlineData("open", "change", "false", "/shelves?open=false")]
    public async Task A_control_over_a_member_moves_the_address_as_it_is_used(string id, string type, string value, string address)
    {
        await using var page = await Shown.At("/shelves");

        var frames = await page.Send(id, type, value);

        Assert.Equal([address], frames.Select(LiveFrames.HistoryUrl).OfType<string>());
    }

    [Theory]
    [InlineData("data-rask-bind-on=\"action\"", "waits")]
    [InlineData("data-rask-bind-on=\"blur\"", "left")]
    [InlineData("data-rask-bind-on=\"action\"", "draft")] // no member of the address
    [InlineData("data-rask-bind-on=\"action\"", "in-form")]
    [InlineData("data-rask-bind-on=\"action\"", "in-form-dry")]
    [InlineData("data-rask-debounce=\"150\"", "in-look")] // a form that does nothing with a submit
    [InlineData("data-rask-debounce=\"150\"", "name")]
    public async Task A_control_that_says_when_and_one_in_a_form_with_a_submit_speak_then(string mark, string id)
    {
        await using var page = await Shown.At("/shelves");

        var field = page.Tag(id);

        Assert.Contains(mark, field, StringComparison.Ordinal);
    }

    [Fact]
    public async Task In_a_form_with_a_submit_every_member_moves_at_once_as_it_is_submitted()
    {
        await using var page = await Shown.At("/shelves?page=3");

        await page.Send("in-form", "change", "elm");
        var written = await page.Send("in-form-dry", "change", "true");
        var submitted = await page.Send("form", "submit", "");

        Assert.DoesNotContain(written, static f => LiveFrames.HistoryUrl(f) is not null);
        Assert.Equal(["/shelves?page=3&wood=elm&dry=true"], submitted.Select(LiveFrames.HistoryUrl).OfType<string>());
    }

    // The form's model is the page: what the page draws is no part of the model, and reading it there would build it twice.
    [Fact]
    public async Task A_form_over_the_page_itself_leaves_what_the_page_draws_beside_it_alone()
    {
        await using var page = await Shown.At("/sacks?size=large");

        Assert.Contains(" selected", page.Tag("large"), StringComparison.Ordinal);
        Assert.DoesNotContain(" selected", page.Tag("small"), StringComparison.Ordinal);
    }

    // Another action between the typing and the submit: what was typed stands, and neither goes nor is lost.
    [Fact]
    public async Task What_a_form_wrote_stays_in_it_until_the_submit_whatever_else_moves()
    {
        await using var page = await Shown.At("/shelves?page=3");

        await page.Send("in-form", "change", "elm");
        var turned = await page.Click("turn");
        var submitted = await page.Send("form", "submit", "");

        Assert.Equal(["/shelves?page=4"], turned.Select(LiveFrames.HistoryUrl).OfType<string>());
        Assert.Equal(["/shelves?page=4&wood=elm"], submitted.Select(LiveFrames.HistoryUrl).OfType<string>());
    }

    [Fact]
    public async Task Code_that_writes_a_member_a_form_waits_with_moves_it()
    {
        await using var page = await Shown.At("/shelves?wood=oak");

        await page.Send("in-form", "change", "elm");
        var cleared = await page.Click("clear");

        Assert.Equal(["/shelves"], cleared.Select(LiveFrames.HistoryUrl).OfType<string>());
    }

    // A session of the app below, on one address.
    private sealed class Shown(RaskTestHost host, WebSocket ws, string html, string sessionId) : IAsyncDisposable
    {
        public static async Task<Shown> At(string address)
        {
            var host = RaskTestHost.Create<BoxesApp>(static services => services.AddScoped<BoxesSeen>());
            var html = await host.Http.GetStringAsync(address);
            var id = MarkupAssert.SessionId(html);
            var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
            await ws.SendJsonAsync(new { type = "hello", session = id });
            await ws.AttachedAsync(host, id);
            return new Shown(host, ws, html, id);
        }

        /// <summary>What the page last drew.</summary>
        public string Says() => host.Store.Get(sessionId)!.Services.GetRequiredService<BoxesSeen>().Line;

        public async Task<List<string>> Click(string button)
        {
            var handler = Regex.Match(html, $"id=\"{button}\"[^>]*data-rask-on-click=\"([^\"]+)\"").Groups[1].Value;
            await ws.SendJsonAsync(new { id = handler, type = "click" });
            return await ws.SettledAsync();
        }

        /// <summary>The tag with <paramref name="id" />, as the page first drew it.</summary>
        public string Tag(string id) => Regex.Match(html, $"<[a-z]+ [^>]*id=\"{id}\"[^>]*>").Value;

        public async Task<List<string>> Send(string id, string type, string value)
        {
            var handler = Regex.Match(Tag(id), $"data-rask-on-{type}=\"([^\"]+)\"").Groups[1].Value;
            await ws.SendJsonAsync(new { id = handler, type, value });
            return await ws.SettledAsync();
        }

        public async Task Navigate(string path, string query)
        {
            await ws.SendJsonAsync(new { type = "navigate", path, query, replace = false });
            await ws.SettledAsync();
        }

        public ValueTask DisposeAsync()
        {
            ws.Dispose();
            host.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

public sealed class BoxesSeen
{
    public string Line { get; set; } = "";
}

public enum BoxSize
{
    Small,
    Large,
}

public sealed partial class BoxesApp : Component
{
    protected override Component? HeadAssets => Markup.Title["boxes"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Router;
}

/// <summary>A list whose filters, page and order are its address, each written from a button.</summary>
[Route("/boxes")]
public sealed partial class BoxesPage(BoxesSeen seen) : Component
{
    [QueryParam] public string? Name { get; set; }

    [QueryParam] public int Page { get; set; } = 1;

    [QueryParam] public BoxSize Size { get; set; }

    [QueryParam] public bool Open { get; set; } = true;

    [QueryParam] public IReadOnlyList<string>? Marks { get; set; }

    protected override Component? Render()
    {
        seen.Line = $"{Name} {Page} {Size} {(Open ? "open" : "shut")} {string.Join(',', Marks ?? [])}";
        return
        [
            Button.Id("oak").OnClick(() => (Name, Size) = ("oak", BoxSize.Large))["oak"],
            Button.Id("clear").OnClick(() => (Name, Page) = (null, 1))["clear"],
            Button.Id("blank").OnClick(() => Name = "  ")["blank"],
            Button.Id("padded").OnClick(() => Name = " red oak ")["padded"],
            Button.Id("shut").OnClick(() => Open = false)["shut"],
            Button.Id("marks").OnClick(() => Marks = ["a", "b"])["marks"],
            Button.Id("same").OnClick(() => (Name, Page) = ("pine", 3))["same"],
            Button.Id("large").OnClick(() => Size = BoxSize.Large)["large"],
            Button.Id("elsewhere").OnClick(() =>
            {
                Name = "lost";
                Routes.BoxesPage(Page: 9).Go();
            })["elsewhere"],
            Button.Id("slow").OnClick(async () =>
            {
                Name = "ash";
                await Task.Delay(30);
                Page = 4;
            })["slow"],
            P[seen.Line]
        ];
    }
}

/// <summary>A box over what the address says the other way round, and one over a member of the page's own.</summary>
[Route("/turned")]
public sealed partial class TurnedPage : Component
{
    [QueryParam] public bool Open { get; set; } = true;

    private bool Shut { get => !Open; set => Open = !value; }

    private bool Own { get; set; }

    protected override Component? Render() =>
    [
        Input.Bind(() => Shut).Type(InputType.Checkbox).Id("shut"),
        Input.Bind(() => Own).Type(InputType.Checkbox).Id("own")
    ];
}

/// <summary>Two lists, each with a filter and a page of its own, and a member neither reads.</summary>
[Route("/crates")]
public sealed partial class CratesPage : Component
{
    private static readonly string[] Names = [.. Enumerable.Range(1, 90).Select(static n => "crate " + n)];

    [QueryParam] public int Page { get; set; } = 1;

    [QueryParam] public string? Filter { get; set; }

    [QueryParam] public int OtherPage { get; set; } = 1;

    [QueryParam] public string? OtherFilter { get; set; }

    [QueryParam] public int? Edit { get; set; }

    private Query<string[]> Crates => Query(() => Listed().Skip((Page - 1) * 10).Take(10).ToArray());

    private Query<string[]> Others => Query(() => Names.Where(n => OtherFilter is null || n.Contains(OtherFilter, StringComparison.Ordinal)).Skip(Start).Take(10).ToArray());

    private int Start => (OtherPage - 1) * 10;

    private IEnumerable<string> Listed() => Names.Where(n => Filter is null || n.Contains(Filter, StringComparison.Ordinal));

    protected override Component? Render() =>
    [
        Button.Id("filter").OnClick(() => Filter = "oak")["filter"],
        Button.Id("both").OnClick(() => (Filter, Page) = ("oak", 2))["both"],
        Button.Id("edit").OnClick(() => Edit = 7)["edit"],
        Button.Id("other-filter").OnClick(() => OtherFilter = "ash")["other"],
        Button.Id("turn").OnClick(() => Page = 5)["turn"],
        P[(Crates.Data?.Length ?? 0) + (Others.Data?.Length ?? 0)]
    ];
}

/// <summary>Controls over the page's own address, on their own and in forms with and without a submit.</summary>
[Route("/shelves")]
public sealed partial class ShelvesPage : Component
{
    [QueryParam] public string? Name { get; set; }

    [QueryParam] public string? Notes { get; set; }

    [QueryParam] public int? Least { get; set; }

    [QueryParam] public BoxSize Size { get; set; }

    [QueryParam] public bool Open { get; set; } = true;

    [QueryParam] public int Page { get; set; } = 1;

    [QueryParam] public string? Wood { get; set; }

    [QueryParam] public bool Dry { get; set; }

    public string Draft { get; set; } = "";

    private Component Sizes(string id) => Select.Bind(() => Size).Id(id)[Option.Value("Small")["Small"], Option.Value("Large")["Large"]];

    protected override Component? Render() =>
    [
        Input.Bind(() => Name).Id("name"),
        Textarea.Bind(() => Notes).Id("notes"),
        Input.Bind(() => Least).Id("least"),
        Sizes("size"),
        Input.Bind(() => Open).Id("open"),
        Input.Bind(() => Name).Defer().Id("waits"),
        Input.Bind(() => Name).Blur().Id("left"),
        Input.Bind(() => Draft).Id("draft"),
        Form.Model(this).Id("form").OnSubmit(static () => { })[
            Input.Bind(() => Wood).Id("in-form"),
            Input.Bind(() => Dry).Id("in-form-dry")
        ],
        Button.Id("turn").OnClick(() => Page++)["turn"],
        Button.Id("clear").OnClick(() => Wood = null)["clear"],
        Form.Model(this)[Input.Bind(() => Name).Id("in-look")]
    ];
}

/// <summary>A select whose options are made as it is drawn, beside a form over the page.</summary>
[Route("/sacks")]
public sealed partial class SacksPage : Component
{
    [QueryParam] public BoxSize Size { get; set; }

    [QueryParam] public bool Dry { get; set; }

    protected override Component? Render() =>
    [
        Select.Bind(() => Size)[Enum.GetValues<BoxSize>().Select(static size => Option.Key(size).Value(size.ToString()).Id(size.ToString().ToLowerInvariant())[size.ToString()])],
        Form.Model(this).OnSubmit(static () => { })[Input.Bind(() => Dry)]
    ];
}
