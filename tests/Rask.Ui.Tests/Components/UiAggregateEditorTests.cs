using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Messaging;
using Rask.Core.Routing;
using Rask.Data;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>The crew list, with its editor over it, as a list page writes it.</summary>
[Route("/ui-aggregate-editor/crew")]
public sealed partial class AggregateEditorCrewPage(RouteState route) : Component
{
    // The page's own state, which no address holds: a row ticked in the list.
    private bool _ticked;

    /// <summary>What the editor's <c>saved:</c> and <c>deleted:</c> said last.</summary>
    public static string? Said { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            P.Id("at")[route.Path + "?" + string.Join('&', route.Query.OrderBy(q => q.Key, StringComparer.Ordinal).Select(q => q.Key + "=" + q.Value))],
            A.Id("new").Href(Routes.AggregateEditorCrewPage().AsLeft().New())["New crew member"],
            Button.Id("open-new").OnClick(() => Routes.AggregateEditorCrewPage().AsLeft().New().Go().Pushing())["New"],
            Button.Id("tick").OnClick(() => { _ticked = true; })["Tick"],
            P.Id("ticked")[_ticked ? "ticked" : "unticked"],
            Crew.Editor(saved: c => Said = "saved " + c.Name, deleted: () => Said = "deleted")[f => [
                Input.Bind(() => f.Name).Id("name")
            ]]
        ];
}

/// <summary>The same list whose editor is a sheet with a heading of its own.</summary>
[Route("/ui-aggregate-editor/wide-crew")]
public sealed partial class AggregateEditorWideCrewPage : Component
{
    /// <inheritdoc />
    protected override Component? Render() =>
        Main[Crew.Editor().Flyout().Heading("Sign on")[f => [Input.Bind(() => f.Name).Id("name")]]];
}

/// <summary>The crew list whose editor starts a new record's fields and asks before a filled form is left.</summary>
[Route("/ui-aggregate-editor/started-crew")]
public sealed partial class AggregateEditorStartedCrewPage : Component
{
    /// <inheritdoc />
    protected override Component? Render() =>
        Main[Crew.Editor().ConfirmLeave("Leave the crew member?").Starting(c => c.Name = "Nemo")[f => [Input.Bind(() => f.Name).Id("name")]]];
}

/// <summary>The crew list whose editor draws forms of the page's own: the escape for a create and update that differ.</summary>
[Route("/ui-aggregate-editor/own-crew")]
public sealed partial class AggregateEditorOwnFormsPage : Component
{
    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Crew.Editor()
                .New(Form.For(Crew.Create)[f => [Input.Bind(() => f.Name).Id("own-name")]])
                .Edit(id => P.Id("own-edit")["Editing " + id.ToString(CultureInfo.InvariantCulture)])
        ];
}

/// <summary>The crew list whose editor was given no fields.</summary>
[Route("/ui-aggregate-editor/unwritten-crew")]
public sealed partial class AggregateEditorUnwrittenPage : Component
{
    /// <inheritdoc />
    protected override Component? Render() => Main[Crew.Editor()];
}

/// <summary>
///     <c>Crew.Editor(saved: …, deleted: …)[f =&gt; …]</c>: the aggregate's editor over its list, at the list's
///     <c>/new</c> and <c>/{id}/edit</c>, its forms the generated <c>Create</c> and <c>Update</c> over one model.
/// </summary>
[Collection(AggregateEditorCollection.Name)]
public sealed partial class UiAggregateEditorTests : IDisposable
{
    private const string List = "/ui-aggregate-editor/crew";

    private readonly InMemorySqlite _store = new();

    public UiAggregateEditorTests() => AggregateEditorCrewPage.Said = null;

    public void Dispose() => _store.Dispose();

    [Fact]
    public void At_the_lists_own_address_the_editor_is_closed_and_holds_nothing()
    {
        var page = Rendered.Visit(List + "?q=ada");

        Assert.Equal("false", page.Find("dialog").Attribute("data-rask-modal-open"));
        Assert.False(page.Exists("#name"));
    }

    [Fact]
    public void At_new_it_opens_over_the_list_headed_by_the_aggregates_name_with_an_empty_form_and_no_Delete()
    {
        var page = Rendered.Visit(List + "/new");

        Assert.Equal("true", page.Find("dialog").Attribute("data-rask-modal-open"));
        Assert.Equal("New crew member", page.TextOf("dialog h2"));
        Assert.Equal("", page.Find("#name").Attribute("value") ?? "");
        Assert.False(page.Exists("#editor-delete"));
    }

    [Fact]
    public void The_link_to_a_new_one_keeps_the_query_the_list_stands_at()
    {
        var page = Rendered.Visit(List + "?q=ada&page=2");

        Assert.Equal(List + "/new?q=ada&page=2", page.Find("#new").Attribute("href"));
    }

    [Fact]
    public async Task What_the_list_holds_of_its_own_survives_its_editor_opening_and_closing()
    {
        var page = Rendered.Visit(List + "?q=ada");
        await page.On("#tick").Click();

        await page.On("#open-new").Click();
        var open = page.Find("dialog").Attribute("data-rask-modal-open");
        await page.On("dialog").Raise("close");

        Assert.Equal("true", open);
        Assert.Equal("ticked", page.TextOf("#ticked"));
        Assert.Equal(List + "?q=ada", page.TextOf("#at"));
        Assert.False(page.Exists("#name"));
    }

    [Fact]
    public async Task At_a_stored_records_edit_it_opens_with_the_record_read_and_a_Delete()
    {
        await using var database = await StartAsync();
        var ada = await CrewAsync("Ada");

        var page = Rendered.Visit($"{List}/{ada}/edit");

        Assert.Equal("Edit crew member", page.TextOf("dialog h2"));
        Assert.Equal("Ada", page.Find("#name").Attribute("value"));
        Assert.Equal("Delete", page.TextOf("#editor-delete"));
    }

    [Fact]
    public async Task A_new_one_saved_is_stored_handed_to_saved_and_the_list_stands_at_its_query_again()
    {
        await using var database = await StartAsync();
        var page = Rendered.Visit(List + "/new?q=ada");

        await page.On("#name").Change("Grace");
        await page.On("form").Submit();

        Assert.Equal("saved Grace", AggregateEditorCrewPage.Said);
        Assert.Equal(List + "?q=ada", page.TextOf("#at"));
        Assert.False(page.Exists("#name"));
        Assert.Equal(["Grace"], await database.Context.Set<Crew>().Select(c => c.Name).ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_editor_given_no_saved_says_the_save_in_a_toast_named_after_the_aggregate()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        var page = Rendered.Visit("/ui-aggregate-editor/wide-crew/new");

        await page.On("#name").Change("Grace");
        await page.On("form").Submit();

        toasts.Shown("Crew member saved.").Once();
        toasts.Shown("Crew member saved.").As(ToastLevel.Success);
    }

    [Fact]
    public async Task An_editor_given_saved_says_nothing_of_its_own()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        var page = Rendered.Visit(List + "/new");

        await page.On("#name").Change("Grace");
        await page.On("form").Submit();

        Assert.Equal("saved Grace", AggregateEditorCrewPage.Said);
        toasts.Shown("Crew member saved.").Never();
    }

    [Fact]
    public async Task A_stored_one_saved_is_changed_and_handed_to_saved()
    {
        await using var database = await StartAsync();
        var ada = await CrewAsync("Ada");
        var page = Rendered.Visit($"{List}/{ada}/edit");

        await page.On("#name").Change("Ada Lovelace");
        await page.On("form").Submit();

        Assert.Equal("saved Ada Lovelace", AggregateEditorCrewPage.Said);
        Assert.Equal(List + "?", page.TextOf("#at"));
        Assert.Equal(["Ada Lovelace"], await database.Context.Set<Crew>().AsNoTracking().Select(c => c.Name).ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Closing_it_goes_to_the_list_with_the_query_its_address_kept()
    {
        await using var database = await StartAsync();
        var ada = await CrewAsync("Ada");
        var page = Rendered.Visit($"{List}/{ada}/edit?q=ada&page=2");

        await page.On("dialog").Raise("close");

        Assert.Equal(List + "?page=2&q=ada", page.TextOf("#at"));
        Assert.Equal("false", page.Find("dialog").Attribute("data-rask-modal-open"));
        Assert.Null(AggregateEditorCrewPage.Said);
    }

    [Fact]
    public async Task A_Delete_the_aggregates_rules_refuse_shows_why_and_deletes_nothing()
    {
        await using var database = await StartAsync();
        var captain = await CrewAsync(Crew.Captain);
        var page = Rendered.Visit($"{List}/{captain}/edit");

        await page.On("#editor-delete").Click();

        Assert.Equal(Crew.CaptainStays, page.TextOf("#editor-delete-refused"));
        Assert.Null(AggregateEditorCrewPage.Said);
        Assert.Equal(1, await database.Context.Set<Crew>().CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_record_saved_meanwhile_with_every_field_as_the_form_shows_it_is_saved_on_the_first_press()
    {
        await using var database = await StartAsync();
        var ada = await CrewAsync("Ada");
        var page = Rendered.Visit($"{List}/{ada}/edit");
        await RenamedElsewhereAsync(ada, "Grace");
        await RenamedElsewhereAsync(ada, "Ada");

        await page.On("#name").Change("Ada Lovelace");
        await page.On("form").Submit();

        Assert.Equal("saved Ada Lovelace", AggregateEditorCrewPage.Said);
        Assert.Equal(["Ada Lovelace"], await NamesAsync(database));
    }

    [Fact]
    public async Task A_record_somebody_renamed_meanwhile_keeps_their_name_at_the_first_press_and_what_was_typed_is_saved_by_the_second()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        var ada = await CrewAsync("Ada");
        var page = Rendered.Visit($"{List}/{ada}/edit");
        await RenamedElsewhereAsync(ada, "Grace");

        await page.On("#name").Change("Ada Lovelace");
        await page.On("form").Submit();
        var (stored, typed, said) = (await NamesAsync(database), page.Find("#name").Attribute("value"), AggregateEditorCrewPage.Said);
        await page.On("form").Submit();

        Assert.Equal(["Grace"], stored);
        Assert.Equal(("Ada Lovelace", null), (typed, said));
        toasts.Shown("Someone changed this meanwhile. We reloaded it — review it and try again.").Once();
        Assert.Equal("saved Ada Lovelace", AggregateEditorCrewPage.Said);
        Assert.Equal(["Ada Lovelace"], await NamesAsync(database));
    }

    [Fact]
    public async Task A_Delete_of_a_record_somebody_renamed_meanwhile_is_refused_once_with_the_editor_open_and_the_second_press_deletes_it()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        using var services = SayingYes.Services();
        var ada = await CrewAsync("Ada");
        var page = Rendered.Visit($"{List}/{ada}/edit", services);
        await RenamedElsewhereAsync(ada, "Grace");

        await page.On("#editor-delete").Click();
        var (stored, open, said) = (await NamesAsync(database), page.Exists("#name"), AggregateEditorCrewPage.Said);
        await page.On("#editor-delete").Click();

        Assert.Equal(["Grace"], stored);
        Assert.Equal((true, null), (open, said));
        toasts.Shown("Someone changed this meanwhile. We reloaded it — review it and try again.").Once();
        Assert.Equal("deleted", AggregateEditorCrewPage.Said);
        Assert.Empty(await NamesAsync(database));
    }

    [Fact]
    public async Task A_Delete_of_a_record_whose_fields_stand_as_the_editor_shows_them_deletes_it_on_the_first_press()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        using var services = SayingYes.Services();
        var ada = await CrewAsync("Ada");
        var page = Rendered.Visit($"{List}/{ada}/edit", services);
        await RenamedElsewhereAsync(ada, "Grace");
        await RenamedElsewhereAsync(ada, "Ada");

        await page.On("#editor-delete").Click();

        Assert.Equal("deleted", AggregateEditorCrewPage.Said);
        Assert.Empty(await NamesAsync(database));
        toasts.Shown("Someone changed this meanwhile. We reloaded it — review it and try again.").Never();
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
        toasts.Shown("Someone changed this meanwhile. We reloaded it — review it and try again.").Once();
    }

    [Fact]
    public async Task An_id_no_record_has_draws_no_form()
    {
        await using var database = await StartAsync();

        var page = Rendered.Visit($"{List}/999/edit");

        Assert.False(page.Exists("#name"));
    }

    [Fact]
    public void An_id_the_aggregate_cannot_read_is_not_found() =>
        Assert.ThrowsAny<NotFound>(() => Rendered.Visit($"{List}/seven/edit"));

    [Fact]
    public void A_new_records_fields_start_as_the_editor_says()
    {
        var page = Rendered.Visit("/ui-aggregate-editor/started-crew/new");

        Assert.Equal("Nemo", page.Find("#name").Attribute("value"));
    }

    [Fact]
    public void Forms_of_the_pages_own_are_drawn_at_new_and_at_edit()
    {
        var created = Rendered.Visit("/ui-aggregate-editor/own-crew/new");
        var edited = Rendered.Visit("/ui-aggregate-editor/own-crew/7/edit");

        Assert.True(created.Exists("#own-name"));
        Assert.Equal("Editing 7", edited.TextOf("#own-edit"));
    }

    [Theory]
    [InlineData("/ui-aggregate-editor/unwritten-crew/new", ".New(")]
    [InlineData("/ui-aggregate-editor/unwritten-crew/7/edit", ".Edit(")]
    public void An_editor_given_no_fields_says_which_step_to_write(string address, string step)
    {
        var error = Assert.ThrowsAny<InvalidOperationException>(() => Rendered.Visit(address));

        Assert.Contains(step, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_flyout_is_a_sheet_from_the_right_under_the_heading_it_was_given()
    {
        var page = Rendered.Visit("/ui-aggregate-editor/wide-crew/new");

        var dialog = page.Find("dialog");

        Assert.True(dialog.HasClass("md:w-[min(84rem,100vw)]"));
        Assert.True(dialog.Attributes.ContainsKey("data-ui-flyout"));
        Assert.Equal("Sign on", page.TextOf("dialog h2"));
    }

    [Fact]
    public void A_link_to_an_editor_of_a_page_that_draws_none_is_refused()
    {
        var at = new RouteUrl("/ui-aggregate-editor/elsewhere", default, typeof(AggregateEditorElsewherePage));

        Assert.Throws<InvalidOperationException>(() => at.New());
        Assert.Throws<InvalidOperationException>(() => at.Edit(7));
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);

    private static Task RenamedElsewhereAsync(int id, string name) => Crew.Update(id, new() { Name = name }, TestContext.Current.CancellationToken);

    private static Task<List<string>> NamesAsync(TestDatabase database) =>
        database.Context.Set<Crew>().AsNoTracking().Select(c => c.Name).ToListAsync(TestContext.Current.CancellationToken);

    private static async Task<int> CrewAsync(string name)
    {
        var crew = await Crew.Create(new() { Name = name }, TestContext.Current.CancellationToken);
        return crew.Id;
    }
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

/// <summary>A page that draws no editor: no <c>/new</c> under it.</summary>
[Route("/ui-aggregate-editor/elsewhere")]
public sealed partial class AggregateEditorElsewherePage : Component
{
    /// <inheritdoc />
    protected override Component? Render() => P["Elsewhere"];
}

/// <summary>The crew page's <c>Said</c> is static: its tests run one at a time.</summary>
[CollectionDefinition(Name)]
public sealed class AggregateEditorCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "aggregate-editor";
}
