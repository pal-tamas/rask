using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Data;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>The crew list the flyouts open over, as a list page writes it.</summary>
[Route("/ui-flyout/crew")]
public sealed partial class FlyoutCrewPage(RouteState route) : Component
{
    // The page's own state, which no address holds: a row ticked in the list.
    private bool _ticked;

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            P.Id("at")[route.Path + "?" + string.Join('&', route.Query.OrderBy(q => q.Key, StringComparer.Ordinal).Select(q => q.Key + "=" + q.Value))],
            A.Id("create").Href(Routes.FlyoutCrewCreate())["New crew member"],
            Button.Id("open-create").OnClick(() => Routes.FlyoutCrewCreate().Go())["New"],
            Button.Id("tick").OnClick(() => { _ticked = true; })["Tick"],
            P.Id("ticked")[_ticked ? "ticked" : "unticked"]
        ];
}

/// <summary>A new crew member, in a flyout over the list at the entry's address: a plain page that draws the dialog.</summary>
[Route("/ui-flyout/crew/create"), Over<FlyoutCrewPage>]
public sealed partial class FlyoutCrewCreate : Component
{
    private string? Name;

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Dialog.Flyout()[
            Ui.Heading.Level(2)["New crew member"],
            Ui.Form.OnSubmit(() => Crew.Create(Name!))[
                Ui.Input.Bind(() => Name).Label("Name").Id("name"),
                Ui.Button.Submit["Save"]
            ]
        ];
}

/// <summary>A stored crew member's update, its members read off the record as it mounts, in a wide flyout.</summary>
[Route("/ui-flyout/crew/{Id}/update"), Over<FlyoutCrewPage>]
public sealed partial class FlyoutCrewUpdate : Component
{
    private string? Name;
    private string _heading = "";

    /// <summary>The crew member's id.</summary>
    public int Id { get; set; }

    /// <inheritdoc />
    protected override async Task OnMount()
    {
        if (await Crew.Find(Id) is { } crew)
        {
            (Name, _heading) = (crew.Name, crew.Name);
        }
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Dialog.Flyout().Wide()[
            Ui.Heading.Level(2)[$"Edit {_heading}"],
            Ui.Form.OnSubmit(() => Crew.Update(Id, Name!))[
                Ui.Input.Bind(() => Name).Label("Name").Id("name"),
                Ui.Button.Submit["Save"]
            ]
        ];
}

/// <summary>
///     An entry's form in a flyout over its list, at an address named after the entry: the list drawn under it with its
///     query, reopened by its address, and gone back to on a close or a submit the entry took.
/// </summary>
[Collection(AggregateEditorCollection.Name)]
public sealed class FlyoutTests : IDisposable
{
    private const string List = "/ui-flyout/crew";

    private readonly InMemorySqlite _store = new();

    public void Dispose() => _store.Dispose();

    [Fact]
    public void Its_address_opens_it_over_the_list_which_keeps_its_query()
    {
        var page = Rendered.Visit(List + "/create?q=ada");

        Assert.Equal("true", page.Find("dialog").Attribute("data-rask-modal-open"));
        Assert.True(page.Find("dialog").Attributes.ContainsKey("data-ui-flyout"));
        Assert.True(page.Exists("#name"));
        Assert.Equal(List + "/create?q=ada", page.TextOf("#at"));
    }

    [Fact]
    public void A_link_to_it_written_on_the_list_keeps_the_query_the_list_stands_at()
    {
        var page = Rendered.Visit(List + "?q=ada&page=2");

        Assert.Equal(List + "/create?q=ada&page=2", page.Find("#create").Attribute("href"));
        Assert.False(page.Exists("dialog"));
    }

    [Fact]
    public async Task Closing_it_goes_back_to_the_list_at_its_query_and_the_list_keeps_what_it_held()
    {
        var page = Rendered.Visit(List + "?q=ada");
        await page.On("#tick").Click();

        await page.On("#open-create").Click();
        var open = page.Exists("#name");
        await page.On("dialog").Raise("close");

        Assert.True(open);
        Assert.Equal("ticked", page.TextOf("#ticked"));
        Assert.Equal(List + "?q=ada", page.TextOf("#at"));
        Assert.False(page.Exists("dialog"));
    }

    [Fact]
    public async Task A_submit_the_entry_takes_stores_it_and_goes_back_to_the_list()
    {
        await using var database = await StartAsync();
        var page = Rendered.Visit(List + "/create?q=ada");

        await page.On("#name").Change("Grace");
        await page.On("form").Submit();

        Assert.Equal(List + "?q=ada", page.TextOf("#at"));
        Assert.False(page.Exists("dialog"));
        Assert.Equal(["Grace"], await database.Context.Set<Crew>().Select(c => c.Name).ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_update_opens_with_its_members_read_off_the_record_in_a_wide_flyout_and_saves_it()
    {
        await using var database = await StartAsync();
        var ada = await Crew.Create("Ada", TestContext.Current.CancellationToken);
        var page = Rendered.Visit($"{List}/{ada.Id}/update");

        var (shown, heading, sheet) = (page.Find("#name").Attribute("value"), page.TextOf("dialog h2"), page.Find("dialog").Attribute("class"));
        await page.On("#name").Change("Ada Lovelace");
        await page.On("form").Submit();

        Assert.Equal("Ada", shown);
        Assert.Equal("Edit Ada", heading);
        Assert.Contains("md:w-[min(84rem,100vw)]", sheet, StringComparison.Ordinal);
        Assert.Equal(List + "?", page.TextOf("#at"));
        Assert.Equal(["Ada Lovelace"], await database.Context.Set<Crew>().AsNoTracking().Select(c => c.Name).ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_value_the_entrys_rules_refuse_is_refused_under_its_field_before_anything_is_stored()
    {
        await using var database = await StartAsync();
        var page = Rendered.Visit(List + "/create");

        await page.On("#name").Change(new string('x', 41));
        await page.On("form").Submit();

        Assert.True(page.Exists("#name"));
        Assert.NotEqual("", page.TextOf("#name-error"));
        Assert.Empty(await database.Context.Set<Crew>().ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_name_left_empty_is_refused_as_required_by_the_entry_under_its_field()
    {
        await using var database = await StartAsync();
        var page = Rendered.Visit(List + "/create");

        await page.On("form").Submit();

        Assert.True(page.Exists("#name"));
        Assert.Contains(Rules.Required, page.TextOf("#name-error"), StringComparison.Ordinal);
        Assert.Empty(await database.Context.Set<Crew>().ToListAsync(TestContext.Current.CancellationToken));
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
}
