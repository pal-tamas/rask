using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Data;
using Page = Rask.Testing.Page;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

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
            P.Id("ticked")[_ticked ? "ticked" : "unticked"],
        ];
}

/// <summary>A new crew member, in a flyout over the list at the entry's address.</summary>
[Route("/ui-flyout/crew/create"), Over<FlyoutCrewPage>]
public sealed partial class FlyoutCrewCreate : Flyout
{
    private readonly Crew.CreateRequest R = new();

    /// <inheritdoc />
    protected override Component? Render() =>
    [
        Ui.Heading.Level(2)["New crew member"],
        Ui.Form.OnSubmit(() => Crew.Create(R))[
            Ui.Input.Bind(() => R.Name).Label("Name").Id("name"),
            Ui.Button.Submit["Save"]
        ],
    ];
}

/// <summary>A stored crew member's update, its request read off the record, in a wide flyout.</summary>
[Route("/ui-flyout/crew/{Id}/update"), Over<FlyoutCrewPage>]
public sealed partial class FlyoutCrewUpdate : Flyout
{
    /// <summary>The crew member's id.</summary>
    public int Id { get; set; }

    private Crew.UpdateRequest R = new();

    /// <inheritdoc />
    protected override bool Wide => true;

    // The save, a command of the component: its state to show, its refusal under the fields as a lambda's.
    private Command Save => Command(() => Crew.Update(Id, R));

    /// <inheritdoc />
    protected override async Task OnMount() => R = await Crew.UpdateRequest.Of(Id);

    /// <inheritdoc />
    protected override Component? Render() =>
    [
        Ui.Heading.Level(2)[$"Edit {R.Name}"],
        Ui.Form.OnSubmit(Save)[
            Ui.Input.Bind(() => R.Name).Label("Name").Id("name"),
            Ui.Button.Submit.Disabled(Save.IsPending)["Save"]
        ],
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
        var page = Page.Visit(List + "/create?q=ada");

        Assert.Equal("true", page.Find("dialog").Attribute("data-rask-modal-open"));
        Assert.True(page.Find("dialog").Attributes.ContainsKey("data-ui-flyout"));
        Assert.True(page.Exists("#name"));
        Assert.Equal(List + "/create?q=ada", page.TextOf("#at"));
    }

    [Fact]
    public void A_link_to_it_written_on_the_list_keeps_the_query_the_list_stands_at()
    {
        var page = Page.Visit(List + "?q=ada&page=2");

        Assert.Equal(List + "/create?q=ada&page=2", page.Find("#create").Attribute("href"));
        Assert.False(page.Exists("dialog"));
    }

    [Fact]
    public async Task Closing_it_goes_back_to_the_list_at_its_query_and_the_list_keeps_what_it_held()
    {
        var page = Page.Visit(List + "?q=ada");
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
        var page = Page.Visit(List + "/create?q=ada");

        await page.On("#name").Change("Grace");
        await page.On("form").Submit();

        Assert.Equal(List + "?q=ada", page.TextOf("#at"));
        Assert.False(page.Exists("dialog"));
        Assert.Equal(["Grace"], await database.Context.Set<Crew>().Select(c => c.Name).ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_update_opens_with_the_request_read_off_the_record_in_a_wide_flyout_and_saves_it()
    {
        await using var database = await StartAsync();
        var ada = await Crew.Create("Ada", TestContext.Current.CancellationToken);
        var page = Page.Visit($"{List}/{ada.Id}/update");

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
    public async Task A_save_through_a_command_refused_as_stale_leaves_the_flyout_open_and_stores_nothing_of_it()
    {
        await using var database = await StartAsync();
        var ada = await Crew.Create("Ada", TestContext.Current.CancellationToken);
        var page = Page.Visit($"{List}/{ada.Id}/update");
        var meanwhile = await Crew.UpdateRequest.Of(ada.Id, TestContext.Current.CancellationToken);
        meanwhile.Name = "Grace";
        await Crew.Update(ada.Id, meanwhile, TestContext.Current.CancellationToken);

        await page.On("#name").Change("Ada Lovelace");
        await page.On("form").Submit();

        Assert.True(page.Exists("#name"));
        Assert.Equal($"{List}/{ada.Id}/update?", page.TextOf("#at"));
        Assert.Equal(["Grace"], await database.Context.Set<Crew>().AsNoTracking().Select(c => c.Name).ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_member_is_told_its_parameters_rules_as_a_form_over_the_entry_tells_them()
    {
        var page = Page.Visit(List + "/create");

        var name = page.Find("#name");

        Assert.Equal("40", name.Attribute("maxlength"));
    }

    [Fact]
    public async Task A_value_the_entrys_rules_refuse_is_refused_under_its_field_before_anything_is_stored()
    {
        await using var database = await StartAsync();
        var page = Page.Visit(List + "/create");

        await page.On("#name").Change(new string('x', 41));
        await page.On("form").Submit();

        Assert.True(page.Exists("#name"));
        Assert.NotEqual("", page.TextOf("#name-error"));
        Assert.Empty(await database.Context.Set<Crew>().ToListAsync(TestContext.Current.CancellationToken));
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
}
