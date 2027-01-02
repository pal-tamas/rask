using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Data;
using Rask.Wire;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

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
    private readonly Crew.CreateRequest Model = new();

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Dialog.Flyout()[
            Ui.Heading.Level(2)["New crew member"],
            Ui.Form.Model(Model).OnSubmit(r => Crew.Create(r))[r => [
                Ui.Input.Bind(() => r.Name).Label("Name").Id("name"),
                Ui.Button.Submit["Save"]
            ]]
        ];
}

/// <summary>A stored crew member's update, its request read by a query into the form's working copy, in a wide flyout.</summary>
[Route("/ui-flyout/crew/{Id}/update"), Over<FlyoutCrewPage>]
public sealed partial class FlyoutCrewUpdate : Component
{
    /// <summary>The crew member's id.</summary>
    public int Id { get; set; }

    private IReadOnlyList<FieldFailure> _refused = [];

    private Query<Crew.UpdateRequest> Model => Query(() => Crew.UpdateRequest.Of(Id));

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Dialog.Flyout().Wide()[
            Ui.Form.Model(Model).OnSubmit(r => Crew.Update(Id, r))[r => [
                Ui.Heading.Level(2)[$"Edit {r.Name}"],
                Ui.Input.Bind(() => r.Name).Label("Name").Id("name"),
                Ui.Button.Submit["Save"]
            ]],
            P.Id("delete-refused")[string.Join(" ", _refused.Select(static failure => failure.Message))],
            Button.Id("delete").OnClick(Delete)["Delete"]
        ];

    // As an app writes the delete beside a record's form: what would refuse it is said before anything is asked.
    private async Task Delete()
    {
        _refused = await Crew.DryRunDelete(Id);
        if (_refused.Count > 0 || !await Ui.Confirm.Ask("Delete the crew member?"))
        {
            return;
        }

        await Crew.Delete(Id);
        Routes.FlyoutCrewPage().AsLeft().Go().Replacing();
    }
}

/// <summary>A new crew member whose save asks first, in a method of its own, and tells how the save went.</summary>
[Route("/ui-flyout/crew/ask"), Over<FlyoutCrewPage>]
public sealed partial class FlyoutCrewAsk : Component
{
    private readonly Crew.CreateRequest Model = new();

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Dialog.Flyout()[
            Form.Model(Model).ConfirmLeave("Leave?").OnSubmit(Save)[(_, f) => [
                P.Id("state")[$"{(f.Submitting ? "saving" : "idle")} {(f.Error is null ? "no error" : "error")}"],
                Ui.Input.Bind(() => Model.Name).Label("Name").Id("name"),
                Ui.Button.Submit["Save"]
            ]]
        ];

    private async Task Save(Crew.CreateRequest r)
    {
        await SureOf(r);
        await Crew.Create(r);
    }

    private static Task SureOf(Crew.CreateRequest r) => Ui.Confirm.Require($"Another is called {r.Name}. Save it anyway?");
}

/// <summary>
///     An entry's form in a flyout over its list, at an address named after the entry: the list drawn under it with its
///     query, reopened by its address, and gone back to on a close or a submit the entry took.
/// </summary>
[Collection(CrewCollection.Name)]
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
    public async Task A_submit_the_reader_says_no_to_keeps_the_form_open_as_typed_and_unsaved()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        using var services = Answering.Services(yes: false);
        var page = Rendered.Visit(List + "/ask?q=ada", services);

        await page.On("#name").Change("Grace");
        await page.On("form").Submit();

        Assert.Empty(await NamesAsync(database));
        Assert.True(page.Exists("dialog"), "the sheet closed");
        Assert.Equal("Grace", page.Find("#name").Attribute("value"));
        Assert.Equal("idle no error", page.TextOf("#state"));
        Assert.True(page.Find("form").Attributes.ContainsKey("data-rask-confirm-leave"));
        Assert.False(page.Find("form").Attributes.ContainsKey("data-rask-saved"), "the form counts as saved");
        toasts.Shown("The save failed. Please try again.").Never();
    }

    [Fact]
    public async Task A_submit_the_reader_says_yes_to_is_stored_and_goes_back_to_the_list()
    {
        await using var database = await StartAsync();
        using var services = Answering.Services(yes: true);
        var page = Rendered.Visit(List + "/ask?q=ada", services);

        await page.On("#name").Change("Grace");
        await page.On("form").Submit();

        Assert.Equal(["Grace"], await NamesAsync(database));
        Assert.False(page.Exists("dialog"));
    }

    [Fact]
    public async Task An_update_opens_with_the_request_read_off_the_record_in_a_wide_flyout_and_saves_it()
    {
        await using var database = await StartAsync();
        var ada = await Crew.Create(new() { Name = "Ada" }, TestContext.Current.CancellationToken);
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
    public async Task A_delete_the_aggregates_rules_refuse_says_why_and_deletes_nothing()
    {
        await using var database = await StartAsync();
        using var services = Answering.Services(yes: true);
        var captain = await CrewAsync(Crew.Captain);
        var page = Rendered.Visit($"{List}/{captain}/update", services);

        await page.On("#delete").Click();

        Assert.Equal(Crew.CaptainStays, page.TextOf("#delete-refused"));
        Assert.Equal([Crew.Captain], await NamesAsync(database));
    }

    [Fact]
    public async Task A_delete_of_a_record_somebody_renamed_meanwhile_is_told_once_with_the_form_open_and_the_second_press_deletes_it()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        using var services = Answering.Services(yes: true);
        var ada = await CrewAsync("Ada");
        var page = Rendered.Visit($"{List}/{ada}/update?q=ada", services);
        await RenamedElsewhereAsync(ada, "Grace");

        await page.On("#delete").Click();
        var (stored, open) = (await NamesAsync(database), page.Exists("#name"));
        await page.On("#delete").Click();

        Assert.Equal(["Grace"], stored);
        Assert.True(open);
        toasts.Shown(ChangedMeanwhile).Once();
        Assert.Empty(await NamesAsync(database));
        Assert.Equal(List + "?q=ada", page.TextOf("#at"));
    }

    [Fact]
    public async Task A_delete_of_a_record_whose_fields_stand_as_the_form_shows_them_deletes_it_on_the_first_press()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        using var services = Answering.Services(yes: true);
        var ada = await CrewAsync("Ada");
        var page = Rendered.Visit($"{List}/{ada}/update", services);
        await RenamedElsewhereAsync(ada, "Grace");
        await RenamedElsewhereAsync(ada, "Ada");

        await page.On("#delete").Click();

        Assert.Empty(await NamesAsync(database));
        toasts.Shown(ChangedMeanwhile).Never();
    }

    [Fact]
    public async Task A_row_menus_delete_of_a_record_somebody_renamed_meanwhile_is_refused_once_and_the_second_press_deletes_it()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        var ada = await CrewAsync("Ada");
        var page = Rendered.Render(new CrewRowMenuPage(ada));
        await page.Settled();
        await RenamedElsewhereAsync(ada, "Grace");

        await page.On("[data-rask-key=\"remove\"][role=\"menuitem\"]").Click();
        var stored = await NamesAsync(database);
        await page.Settled();
        await page.On("[data-rask-key=\"remove\"][role=\"menuitem\"]").Click();

        Assert.Equal(["Grace"], stored);
        Assert.Empty(await NamesAsync(database));
        toasts.Shown(ChangedMeanwhile).Once();
    }

    [Fact]
    public async Task An_id_no_record_has_draws_no_form_and_says_the_record_is_not_there()
    {
        await using var database = await StartAsync();

        var page = Rendered.Visit($"{List}/999/update");

        Assert.False(page.Exists("#name"));
        Assert.Equal("It is not there any more.", page.TextOf("dialog [data-ui-callout]"));
    }

    private const string ChangedMeanwhile = "Someone changed this meanwhile. We reloaded it — review it and try again.";

    private static Task RenamedElsewhereAsync(int id, string name) => Crew.Update(id, new() { Name = name }, TestContext.Current.CancellationToken);

    private static Task<List<string>> NamesAsync(TestDatabase database) =>
        database.Context.Set<Crew>().AsNoTracking().Select(c => c.Name).ToListAsync(TestContext.Current.CancellationToken);

    private static async Task<int> CrewAsync(string name) => (await Crew.Create(new() { Name = name }, TestContext.Current.CancellationToken)).Id;

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
}

/// <summary>One crew member as a list shows it, with the row menu whose delete asks first.</summary>
public sealed partial class CrewRowMenuPage(int id) : Component
{
    private Query<Crew?> Member => Query(() => Crew.FindOrDefault(id));

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Table[Ui.TableRows[
            Member.Data is { } member
                ? Ui.TableRow.Key(member.Id)[
                    Ui.TableCell[member.Name],
                    Ui.RowActions.Remove(() => Crew.Delete(member.Id), "Delete crew member")
                ]
                : null
        ]];
}
