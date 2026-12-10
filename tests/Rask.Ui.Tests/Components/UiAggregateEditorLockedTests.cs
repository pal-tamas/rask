using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Data;
using DisplayNameAttribute = System.ComponentModel.DisplayNameAttribute;
using Page = Rask.Testing.Page;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

/// <summary>A deckhand whose watch only a bosun sets: anyone else sees it in the editor, and cannot change it.</summary>
[DisplayName("Deckhand")]
public sealed partial class Deckhand : Aggregate<int>, IVersioned, IUpdatable
{
    private Deckhand() { }

    /// <summary>The deckhand's name.</summary>
    public string Name { get; private set; } = "";

    /// <summary>The watch the deckhand stands, set by the bosun alone.</summary>
    [Authorize(Roles = "Bosun")]
    public int Watch { get; private set; } = DefaultWatch;

    /// <summary>The watch every new deckhand stands until a bosun sets it.</summary>
    public const int DefaultWatch = 1;
}

/// <summary>A rank only a bosun gives: a value object, required, with a default.</summary>
public sealed partial record CadetRank(string Value) : Rask.Values.Text(Value, MaxLength: 20);

/// <summary>A cadet whose rank and pay grade only a bosun sets: a required value object and an int, each with a default.</summary>
[DisplayName("Cadet")]
public sealed partial class Cadet : Aggregate<int>, IVersioned, IUpdatable
{
    private Cadet() { }

    /// <summary>The cadet's name.</summary>
    public string Name { get; private set; } = "";

    /// <summary>The cadet's rank, given by the bosun alone; every cadet starts a midshipman.</summary>
    [Authorize(Roles = "Bosun")]
    public CadetRank Rank { get; private set; } = new("Midshipman");

    /// <summary>The cadet's pay grade, set by the bosun alone; every cadet starts at three.</summary>
    [Authorize(Roles = "Bosun")]
    public int Grade { get; private set; } = DefaultGrade;

    /// <summary>The grade every new cadet has until a bosun sets it.</summary>
    public const int DefaultGrade = 3;
}

/// <summary>A new cadet: a form over the create's request, drawing the three fields.</summary>
[Route("/ui-locked/cadets/create")]
public sealed partial class LockedCadetCreate : Component
{
    private readonly Cadet.CreateRequest Model = new();

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[Ui.Form.Model(Model).OnSubmit(r => Cadet.Create(r))[r => [
            Ui.Input.Bind(() => r.Name).Id("name"),
            Ui.Input.Bind(() => r.Rank).Id("rank"),
            Ui.Input.Bind(() => r.Grade).Id("grade"),
            Ui.Button.Submit["Save"]
        ]]];
}

/// <summary>A new deckhand: a form over the create's request, drawing both fields.</summary>
[Route("/ui-locked/deckhands/create")]
public sealed partial class LockedDeckhandCreate : Component
{
    private readonly Deckhand.CreateRequest Model = new();

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[Ui.Form.Model(Model).OnSubmit(r => Deckhand.Create(r))[r => [
            Ui.Input.Bind(() => r.Name).Id("name"),
            Ui.Input.Bind(() => r.Watch).Id("watch"),
            Ui.Button.Submit["Save"]
        ]]];
}

/// <summary>A stored deckhand's update: its request read by a query into the form's working copy.</summary>
[Route("/ui-locked/deckhands/{Id}/update")]
public sealed partial class LockedDeckhandUpdate : Component
{
    /// <summary>The deckhand's id.</summary>
    public int Id { get; set; }

    private Query<Deckhand.UpdateRequest> Model => Query(() => Deckhand.UpdateRequest.Of(Id));

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[Ui.Form.Model(Model).OnSubmit(r => Deckhand.Update(Id, r))[r => [
            Ui.Input.Bind(() => r.Name).Id("name"),
            Ui.Input.Bind(() => r.Watch).Id("watch"),
            Ui.Button.Submit["Save"]
        ]]];
}

/// <summary>
///     A member of the generated <c>Create</c> and <c>Update</c> under its own <c>[Authorize]</c>: the editor shows it read-only to whoever
///     its rule does not admit, and the save keeps what is stored.
/// </summary>
[Collection(AggregateEditorCollection.Name)]
public sealed class UiAggregateEditorLockedTests : IDisposable
{
    private const string Locked = "/ui-locked";

    private readonly InMemorySqlite _store = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _store.Dispose();

    [Fact]
    public async Task A_member_whose_rule_does_not_admit_the_user_is_shown_read_only_and_the_save_keeps_it()
    {
        await using var database = await StartAsync();
        var deckhand = await Deckhand.Create("Ishmael", 2, Token);
        using var sailor = Current.UsePrincipal(Signed("Sailor"));
        var page = Page.Visit($"{Locked}/deckhands/{deckhand.Id}/update");

        var (watchLocked, nameLocked) = (page.Exists("input#watch[readonly]"), page.Exists("input#name[readonly]"));
        await page.On("#name").Change("Queequeg");
        await page.On("form").Submit();

        Assert.True(watchLocked);
        Assert.False(nameLocked);
        var stored = await database.Context.Set<Deckhand>().AsNoTracking().SingleAsync(Token);
        Assert.Equal(("Queequeg", 2), (stored.Name, stored.Watch));
    }

    [Fact]
    public async Task A_member_whose_rule_does_not_admit_the_user_is_read_only_on_a_new_row_too_and_the_create_keeps_its_default()
    {
        await using var database = await StartAsync();
        using var sailor = Current.UsePrincipal(Signed("Sailor"));
        var page = Page.Visit($"{Locked}/deckhands/create");

        var (watchLocked, nameLocked) = (page.Exists("input#watch[readonly]"), page.Exists("input#name[readonly]"));
        await page.On("#name").Change("Queequeg");
        await page.On("form").Submit();

        Assert.True(watchLocked);
        Assert.False(nameLocked);
        var rows = await database.Context.Set<Deckhand>().AsNoTracking().ToListAsync(Token);
        var said = rows.Count == 1 ? "" : page.TextOf("main");
        Assert.True(rows.Count == 1, "nothing was created; the page says: " + said);
        Assert.Equal(("Queequeg", Deckhand.DefaultWatch), (rows[0].Name, rows[0].Watch));
    }

    [Fact]
    public async Task A_locked_required_value_object_and_a_locked_int_are_not_required_of_the_user_and_keep_their_defaults_on_a_create()
    {
        await using var database = await StartAsync();
        using var sailor = Current.UsePrincipal(Signed("Sailor"));
        var page = Page.Visit($"{Locked}/cadets/create");

        var locked = (page.Exists("input#rank[readonly]"), page.Exists("input#grade[readonly]"), page.Exists("input#name[readonly]"));
        await page.On("#name").Change("Pip");
        await page.On("form").Submit();

        Assert.Equal((true, true, false), locked);
        var rows = await database.Context.Set<Cadet>().AsNoTracking().ToListAsync(Token);
        Assert.True(rows.Count == 1, "nothing was created; the page says: " + (rows.Count == 1 ? "" : page.TextOf("main")));
        Assert.Equal(("Pip", "Midshipman", Cadet.DefaultGrade), (rows[0].Name, rows[0].Rank.Value, rows[0].Grade));
    }

    [Fact]
    public async Task A_member_whose_rule_admits_the_user_is_edited_as_any_other()
    {
        await using var database = await StartAsync();
        var deckhand = await Deckhand.Create("Ishmael", 2, Token);

        using var bosun = Current.UsePrincipal(Signed("Bosun"));
        var page = Page.Visit($"{Locked}/deckhands/{deckhand.Id}/update");

        Assert.False(page.Exists("input#watch[readonly]"));
        Assert.Equal("2", page.Find("#watch").Attribute("value"));
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: Token);
}
