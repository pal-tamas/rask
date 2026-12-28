using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Data;
using DisplayNameAttribute = System.ComponentModel.DisplayNameAttribute;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>What only a bosun writes: an [Authorize] of the app's own, since ASP.NET's own cannot go on a property.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class BosunsOnlyAttribute : AuthorizeAttribute;

/// <summary>A deckhand whose watch only a bosun sets: anyone else sees it in the form, and cannot change it.</summary>
[DisplayName("Deckhand")]
public sealed partial class Deckhand : Aggregate<int>
{
    private Deckhand() { }

    /// <summary>The deckhand's name.</summary>
    public string Name { get; private set; } = "";

    /// <summary>The watch the deckhand stands, set by the bosun alone.</summary>
    [BosunsOnly(Roles = "Bosun")]
    public int Watch { get; private set; }

    public static Task<Deckhand> Create(CreateRequest r) => Create<Deckhand>(r);
    public void Update(UpdateRequest r) => base.Update(r);

    /// <summary>A step only a bosun takes.</summary>
    [Authorize(Roles = "Bosun")]
    public void Post(int watch) => Watch = watch;
}

/// <summary>A deckhand's forms: the update, which shows a member not everybody writes, and a step not everybody takes.</summary>
[Route("/ui-request-form/deckhands/{Id}")]
public sealed partial class DeckhandFormsPage : Component
{
    /// <summary>The deckhand's id.</summary>
    public int Id { get; set; }

    private Query<Deckhand.UpdateRequest> Update => Query(() => Deckhand.UpdateRequest.Of(Id));

    private Query<Deckhand.PostRequest> Post => Query(() => Deckhand.PostRequest.Of(Id));

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Ui.Form.Model(Update).Id("update").OnSubmit(r => Deckhand.Update(Id, r))[r => [
                Input.Bind(() => r.Name).Id("name"),
                Input.Bind(() => r.Watch).Id("watch")
            ]],
            Ui.Form.Model(Post).Id("post").OnSubmit(r => Deckhand.Post(Id, r))[r => [
                Input.Bind(() => r.Watch).Id("posted"),
                Ui.Button.Submit["Post"]
            ]]
        ];
}

/// <summary>
///     Who may write what a request's form shows: a member under its own <c>[Authorize]</c> is read-only to whoever its rule
///     does not admit, and the form of an entry whose rule does not admit them is drawn with every control disabled.
/// </summary>
[Collection(AggregateEditorCollection.Name)]
public sealed class UiRequestFormAccessTests : IDisposable
{
    private const string Page = "/ui-request-form/deckhands";

    private readonly InMemorySqlite _store = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _store.Dispose();

    [Fact]
    public async Task A_member_whose_rule_does_not_admit_the_user_is_shown_read_only_and_the_save_keeps_it()
    {
        await using var database = await StartAsync();
        var deckhand = await Deckhand.Create(new() { Name = "Ishmael", Watch = 2 }, Token);
        using var sailor = Current.UsePrincipal(Signed("Sailor"));
        var page = Rendered.Visit($"{Page}/{deckhand.Id}");

        var (watchLocked, nameLocked) = (page.Exists("input#watch[readonly]"), page.Exists("input#name[readonly]"));
        await page.On("#name").Change("Queequeg");
        await page.On("#update").Submit();

        Assert.True(watchLocked);
        Assert.False(nameLocked);
        var stored = await database.Context.Set<Deckhand>().AsNoTracking().SingleAsync(Token);
        Assert.Equal(("Queequeg", 2), (stored.Name, stored.Watch));
    }

    [Fact]
    public async Task A_member_whose_rule_admits_the_user_is_edited_as_any_other()
    {
        await using var database = await StartAsync();
        var deckhand = await Deckhand.Create(new() { Name = "Ishmael", Watch = 2 }, Token);

        using var bosun = Current.UsePrincipal(Signed("Bosun"));
        var page = Rendered.Visit($"{Page}/{deckhand.Id}");

        Assert.False(page.Exists("input#watch[readonly]"));
        Assert.Equal("2", page.Find("#watch").Attribute("value"));
    }

    [Fact]
    public async Task The_form_of_an_entry_that_does_not_admit_the_user_is_disabled_and_a_submit_sent_all_the_same_changes_nothing()
    {
        await using var database = await StartAsync();
        var deckhand = await Deckhand.Create(new() { Name = "Ishmael", Watch = 2 }, Token);
        using var sailor = Current.UsePrincipal(Signed("Sailor"));
        var page = Rendered.Visit($"{Page}/{deckhand.Id}");

        var (post, update) = (page.Exists("#post fieldset[disabled] #posted"), page.Exists("#update fieldset"));
        await page.On("#post").Submit();

        Assert.True(post);
        Assert.False(update);
        Assert.Equal("2", page.Find("#posted").Attribute("value"));
        Assert.Equal(2, (await database.Context.Set<Deckhand>().AsNoTracking().SingleAsync(Token)).Watch);
    }

    [Fact]
    public async Task The_form_of_an_entry_that_admits_the_user_is_filled_in_as_any_other()
    {
        await using var database = await StartAsync();
        var deckhand = await Deckhand.Create(new() { Name = "Ishmael", Watch = 2 }, Token);
        using var bosun = Current.UsePrincipal(Signed("Bosun"));
        var page = Rendered.Visit($"{Page}/{deckhand.Id}");

        await page.On("#posted").Change("4");
        await page.On("#post").Submit();

        Assert.False(page.Exists("fieldset"));
        Assert.Equal(4, (await database.Context.Set<Deckhand>().AsNoTracking().SingleAsync(Token)).Watch);
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: Token);
}
