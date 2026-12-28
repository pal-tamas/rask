using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Data;
using Rendered = Rask.Testing.Rendered;

#pragma warning disable RASK014 // the test owns the roots it renders; there is no parent to build them

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>
///     <c>Ui.Form.Model(query)</c> over <c>Crew.UpdateRequest.Of(id)</c>, submitted by the page's own handler, over a record
///     saved meanwhile: the entry the handler calls saves it when nothing the request holds changed, and refuses it once —
///     nothing overwritten, nothing typed lost — when something did. The handler itself is never run again.
/// </summary>
public sealed class UiRequestFormSavedElsewhereTests : IDisposable
{
    private const string Refused = "Someone changed this meanwhile. We reloaded it — review it and try again.";
    private const string Reopen = "Someone else changed this in the meantime. Reload it and try again.";
    private const string Meanwhile = "Someone changed this meanwhile.";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly InMemorySqlite _store = new();

    public void Dispose() => _store.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_record_saved_meanwhile_with_every_field_as_the_form_read_it_is_saved_on_the_first_press()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        var ada = await Crew.Create("Ada", Token);
        var form = new CrewRequestPage(ada.Id);
        var page = await OpenedAsync(form);
        await page.On("#name").Change("Ada Lovelace");
        await Crew.Update(ada.Id, "Grace", Token);
        await Crew.Update(ada.Id, "Ada", Token);

        await page.On("form").Submit();

        Assert.Equal("Ada Lovelace", (await Crew.Find(ada.Id, Token)).Name);
        Assert.Equal((1, 1), (form.Runs, form.Saves));
        toasts.Shown(Refused).Never();
        toasts.Shown(Reopen).Never();
    }

    [Fact]
    public async Task A_name_somebody_else_saved_is_kept_by_the_first_press_and_what_was_typed_is_saved_by_the_second()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        var ada = await Crew.Create("Ada", Token);
        var form = new CrewRequestPage(ada.Id);
        var page = await OpenedAsync(form);
        await page.On("#name").Change("Ada Lovelace");
        await Crew.Update(ada.Id, "Grace", Token);

        await page.On("form").Submit();
        var (stored, typed, saves) = ((await Crew.Find(ada.Id, Token)).Name, page.Find("#name").Attribute("value"), form.Saves);
        await page.On("form").Submit();

        Assert.Equal(("Grace", "Ada Lovelace", 0), (stored, typed, saves));
        Assert.Equal("Ada Lovelace", (await Crew.Find(ada.Id, Token)).Name);
        Assert.Equal((2, 1), (form.Runs, form.Saves));
        toasts.Shown(Refused).Once();
    }

    [Fact]
    public async Task A_name_saved_again_after_the_reader_was_told_is_told_again()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        var ada = await Crew.Create("Ada", Token);
        var page = await OpenedAsync(new CrewRequestPage(ada.Id));
        await page.On("#name").Change("Ada Lovelace");
        await Crew.Update(ada.Id, "Grace", Token);
        await page.On("form").Submit();

        await Crew.Update(ada.Id, "Joan", Token);
        await page.On("form").Submit();

        Assert.Equal("Joan", (await Crew.Find(ada.Id, Token)).Name);
        Assert.Equal(2, toasts.Shown(Refused).Count);
    }

    [Fact]
    public async Task The_Reload_of_the_refused_form_shows_what_is_stored_now()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        var ada = await Crew.Create("Ada", Token);
        var page = await OpenedAsync(new CrewRequestPage(ada.Id));
        await page.On("#name").Change("Ada Lovelace");
        await Crew.Update(ada.Id, "Grace", Token);
        await page.On("form").Submit();
        await ReadAgainAsync(page, "2");

        await page.Click("Reload");

        Assert.Equal("Grace", page.Find("#name").Attribute("value"));
        Assert.Equal("Grace", (await Crew.Find(ada.Id, Token)).Name);
    }

    [Fact]
    public async Task A_record_deleted_meanwhile_is_said_to_be_and_nothing_is_tried_again()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        var ada = await Crew.Create("Ada", Token);
        var form = new CrewRequestPage(ada.Id);
        var page = await OpenedAsync(form);
        await page.On("#name").Change("Ada Lovelace");
        await Crew.Delete(ada.Id, Token);

        await page.On("form").Submit();

        Assert.Null(await Crew.FindOrDefault(ada.Id, Token));
        Assert.Equal((1, 0), (form.Runs, form.Saves));
        toasts.Shown("Someone deleted this meanwhile.").Once();
    }

    [Fact]
    public async Task The_forms_own_save_is_not_said_to_be_somebody_elses_and_its_next_press_saves_too()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        var ada = await Crew.Create("Ada", Token);
        var form = new CrewRequestPage(ada.Id);
        var page = await OpenedAsync(form);
        await page.On("#name").Change("Ada Lovelace");
        await page.On("form").Submit();

        await ReadAgainAsync(page, "2");
        var drawn = page.Html;
        await page.On("#name").Change("Ada King");
        await page.On("form").Submit();

        Assert.DoesNotContain(Meanwhile, drawn, StringComparison.Ordinal);
        Assert.Equal("Ada King", (await Crew.Find(ada.Id, Token)).Name);
        Assert.Equal(2, form.Saves);
        toasts.Shown(Refused).Never();
        toasts.Shown(Reopen).Never();
    }

    [Fact]
    public async Task A_second_press_before_the_query_has_read_the_first_save_again_saves_too()
    {
        await using var database = await StartAsync();
        using var toasts = Toast.Fake();
        var ada = await Crew.Create("Ada", Token);
        var request = await Crew.UpdateRequest.Of(ada.Id, Token);
        var form = new CrewHeldRequestPage(ada.Id, request);
        var page = Rendered.Render(form);
        await page.On("#name").Change("Ada Lovelace");
        await page.On("form").Submit();

        await page.On("#name").Change("Ada King");
        await page.On("form").Submit();

        Assert.Equal(("Ada King", 2), ((await Crew.Find(ada.Id, Token)).Name, form.Saves));
        toasts.Shown(Refused).Never();
    }

    [Fact]
    public async Task What_the_form_never_shows_written_meanwhile_draws_no_notice_over_what_was_typed()
    {
        await using var database = await StartAsync();
        var ada = await Crew.Create("Ada", Token);
        var page = await OpenedAsync(new CrewRequestPage(ada.Id));
        await page.On("#name").Change("Ada Lovelace");
        await Crew.Update(ada.Id, "Grace", Token);
        await Crew.Update(ada.Id, "Ada", Token);

        await ReadAgainAsync(page, "3");

        Assert.Equal("Ada Lovelace", page.Find("#name").Attribute("value"));
        Assert.DoesNotContain(Meanwhile, page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Another_record_is_taken_as_it_is_read_and_is_no_change_made_meanwhile()
    {
        await using var database = await StartAsync();
        var ada = await Crew.Create("Ada", Token);
        var grace = await Crew.Create("Grace", Token);
        var form = new CrewRequestPage(ada.Id) { Next = grace.Id };
        var page = await OpenedAsync(form);
        await page.On("#name").Change("Ada Lovelace");

        await page.On("#next").Click();
        await UntilAsync(page, () => page.Find("#name").Attribute("value") == "Grace");

        Assert.DoesNotContain(Meanwhile, page.Html, StringComparison.Ordinal);
    }

    private Task<TestDatabase> StartAsync() => TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: Token);

    // The page's query, having read the record again at the version.
    private static async Task ReadAgainAsync(Rendered page, string version)
    {
        await page.On("#reread").Click();
        await UntilAsync(page, () => page.TextOf("#version") == version);
    }

    // The form once its query has answered, as a live session draws it once the read lands.
    private static async Task<Rendered> OpenedAsync(CrewRequestPage form)
    {
        var page = Rendered.Render(form);
        await UntilAsync(page, () => page.Exists("#name"));
        return page;
    }

    private static async Task UntilAsync(Rendered page, Func<bool> drawn)
    {
        var deadline = DateTimeOffset.UtcNow + Patience;
        while (!drawn())
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The page never drew it: " + page.Html);
            await Task.Delay(20, Token);
            page.Render();
        }
    }

    private sealed class CrewHeldRequestPage(int id, Crew.UpdateRequest request) : Component
    {
        internal int Saves { get; private set; }

        protected override Component? Render() =>
            Ui.Form.Model(request).OnSubmit(async r =>
            {
                await Crew.Update(id, r);
                Saves++;
            })[r => [Input.Bind(() => r.Name).Id("name"), Button["Save"]]];
    }
}

// Beside the tests, not in them: a query follows the values its lambda reads only in a component generated code can name.
internal sealed partial class CrewRequestPage(int id) : Component
{
    private int _id = id;

    private Query<Crew.UpdateRequest> Model => Query(() => Crew.UpdateRequest.Of(_id));

    internal int Next { get; init; }

    internal int Runs { get; private set; }

    internal int Saves { get; private set; }

    protected override Component? Render() =>
    [
        P.Id("version")[Model.Data?.Version?.Value.ToString(CultureInfo.InvariantCulture)],
        P.Id("asked")[string.Create(CultureInfo.InvariantCulture, $"{_id} {(Model.IsPlaceholderData ? "on its way" : "read")} {Model.Data?.Name} {System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Model.Question)} {QuerySites.Find(typeof(CrewRequestPage), "Model", 0).HasKey}")],
        Button.Id("reread").Type(ButtonType.Button).OnClick(() => Model.Reload())["Read again"],
        Button.Id("next").Type(ButtonType.Button).OnClick(() => _id = Next)["Next"],
        Ui.Form.Model(Model).OnSubmit(Save)[r => [Input.Bind(() => r.Name).Id("name"), Button["Save"]]],
    ];

    private async Task Save(Crew.UpdateRequest request)
    {
        Runs++;
        await Crew.Update(_id, request);
        Saves++;
    }
}
