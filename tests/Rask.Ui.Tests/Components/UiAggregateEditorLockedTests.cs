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

/// <summary>A deckhand whose watch only a bosun sets: anyone else sees it in the editor, and cannot change it.</summary>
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

/// <summary>The deckhands' list, its editor drawing both fields.</summary>
[Route("/ui-aggregate-editor/deckhands")]
public sealed partial class AggregateEditorDeckhandsPage : Component
{
    /// <inheritdoc />
    protected override Component? Render() =>
        Main[Deckhand.Editor()[f => [Input.Bind(() => f.Name).Id("name"), Input.Bind(() => f.Watch).Id("watch")]]];
}

/// <summary>
///     A member of the generated <c>Update</c> under its own <c>[Authorize]</c>: the editor shows it read-only to whoever
///     its rule does not admit, and the save keeps what is stored.
/// </summary>
[Collection(AggregateEditorCollection.Name)]
public sealed class UiAggregateEditorLockedTests : IDisposable
{
    private const string List = "/ui-aggregate-editor/deckhands";

    private readonly InMemorySqlite _store = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _store.Dispose();

    [Fact]
    public async Task A_member_whose_rule_does_not_admit_the_user_is_shown_read_only_and_the_save_keeps_it()
    {
        await using var database = await StartAsync();
        var deckhand = await Deckhand.Create(new() { Name = "Ishmael", Watch = 2 }, Token);
        using var sailor = Current.UsePrincipal(Signed("Sailor"));
        var page = Rendered.Visit($"{List}/{deckhand.Id}/edit");

        var (watchLocked, nameLocked) = (page.Exists("input#watch[readonly]"), page.Exists("input#name[readonly]"));
        await page.On("#name").Change("Queequeg");
        await page.On("form").Submit();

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
        var page = Rendered.Visit($"{List}/{deckhand.Id}/edit");

        Assert.False(page.Exists("input#watch[readonly]"));
        Assert.Equal("2", page.Find("#watch").Attribute("value"));
    }

    [Fact]
    public async Task An_aggregate_that_declares_no_public_Delete_has_an_editor_with_no_Delete()
    {
        await using var database = await StartAsync();
        var deckhand = await Deckhand.Create(new() { Name = "Ishmael", Watch = 2 }, Token);

        using var bosun = Current.UsePrincipal(Signed("Bosun"));
        var page = Rendered.Visit($"{List}/{deckhand.Id}/edit");

        Assert.True(page.Exists("#name"));
        Assert.False(page.Exists("#editor-delete"));
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: Token);
}
