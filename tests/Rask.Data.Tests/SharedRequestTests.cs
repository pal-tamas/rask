#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Forms;
using Rask.Testing;

namespace Rask.Data.Tests;

using static Rask.Markup;

/// <summary>
///     What a create and an update both have is drawn by one method over <c>Barkentine.IRequest</c>, and each form goes by its own request all the same: what is
///     typed lands in it, its rules speak, and it is saved by its own entry.
/// </summary>
public sealed class SharedRequestTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The method both windows use: a text, a number, a value object of several values, and rows with their buttons.
    private static IEnumerable<Component?> Fields(Barkentine.IRequest r) =>
    [
        Input.Bind(() => r.Name).Id("name"),
        Input.Bind(() => r.Paint).Id("paint"),
        Input.Bind(() => r.Masts).Id("masts"),
        Input.Bind(() => r.Motto).Id("motto"),
        Div[r.Sails.Select((sail, i) => (Component)Div.Key(sail)[
            Input.Bind(() => r.Sails[i].Cloth).Id($"cloth-{i}"),
            Input.Bind(() => sail.Area).Id($"area-{i}"),
            Validation.Message.Template(errors => P[string.Join(' ', errors)]).For(() => sail.Area),
            Button.Type(ButtonType.Button).Id($"remove-{i}").OnClick(() => r.Sails.Remove(sail))["Remove"]
        ])],
        Button.Type(ButtonType.Button).Id("add").OnClick(() => r.Sails.Add().Cloth = "canvas")["Add"],
        Div.Class("paint-said")[Validation.Message.Template(errors => P[string.Join(' ', errors)]).For(() => r.Paint)],
        Validation.Message.Template(errors => P[string.Join(' ', errors)]).For(() => r.Masts),
    ];

    [Fact]
    public async Task One_method_draws_and_saves_a_create_and_an_update()
    {
        await using var database = await Started();
        var made = Rendered.Render(new CreateForm());
        await made.On("#name").Change("Pamir");
        await made.On("#paint").Change("black");
        await made.On("#masts").Change("4");
        await made.On("#add").Click();
        await made.On("#area-0").Change("120");
        await made.On("form").Submit();
        await made.Settled();
        var stored = Assert.Single(await Barkentine.All);

        var changed = Rendered.Render(new UpdateForm(stored.Id));
        await changed.Settled();
        Assert.Equal(("Pamir", "4", "canvas"), (Value(changed, "#name"), Value(changed, "#masts"), Value(changed, "#cloth-0")));
        await changed.On("#motto").Change("Steady");
        await changed.On("#add").Click();
        await changed.On("#cloth-1").Change("hemp");
        await changed.On("#area-1").Change("30");
        await changed.On("#remove-0").Click();
        await changed.On("form").Submit();
        await changed.Settled();

        var after = (await database.Load<Barkentine>(stored.Id, Token))!;
        Assert.Equal(("Pamir", 4, "Steady"), (after.Name, after.Masts, after.Motto));
        Assert.Equal([("hemp", 30)], after.Sails.Select(static s => (s.Cloth, s.Area)));
    }

    [Fact]
    public async Task What_the_entry_refuses_is_told_under_the_shared_field()
    {
        await using var database = await Started();
        var id = await Stored("Passat");
        var page = Rendered.Render(new UpdateForm(id));
        await page.Settled();

        await page.On("#paint").Change("");
        _ = await Record.ExceptionAsync(() => page.On("form").Submit("""{"form":{}}"""));
        var empty = page.TextOf(".paint-said");
        await page.On("#paint").Change("a colour of many words");
        _ = await Record.ExceptionAsync(() => page.On("form").Submit("""{"form":{}}"""));
        var tooLong = page.TextOf(".paint-said");

        Assert.Equal(Rules.Required, empty);
        Assert.Contains("12", tooLong, StringComparison.Ordinal);
        Assert.Equal(("Passat", 3), await Kept(database, id));
    }

    [Fact]
    public async Task A_colleagues_save_meanwhile_is_told_and_not_written_over()
    {
        await using var database = await Started();
        var id = await Stored("Passat");
        var page = Rendered.Render(new UpdateForm(id));
        await page.Settled();
        var theirs = await Barkentine.UpdateRequest.Of(id, Token);
        theirs.Motto = "Theirs";
        await Barkentine.Update(id, theirs, Token);

        await page.On("#motto").Change("Mine");
        _ = await Record.ExceptionAsync(() => page.On("form").Submit());
        await page.Settled();

        Assert.Equal("Theirs", (await database.Load<Barkentine>(id, Token))!.Motto);
    }

    [Fact]
    public void A_member_bound_through_the_interface_is_the_requests_own()
    {
        Barkentine.IRequest create = new Barkentine.CreateRequest(), update = new Barkentine.UpdateRequest();

        var (one, other) = (ExpressionAccessor.Parse(() => create.Name), ExpressionAccessor.Parse(() => update.Name));

        Assert.Equal((typeof(Barkentine.CreateRequest), typeof(Barkentine.UpdateRequest)), (one.Property.DeclaringType, other.Property.DeclaringType));
        Assert.Equal((create, "Name"), (one.Field.Model, one.Field.FieldName));
    }

    [Fact]
    public void Rows_are_added_and_taken_away_on_the_requests_own_list_whichever_way()
    {
        var request = new Barkentine.CreateRequest();
        Barkentine.IRequest shared = request;

        shared.Sails.Add().Cloth = "canvas";
        request.Sails.Add().Cloth = "hemp";
        var gone = shared.Sails.Remove(shared.Sails[0]);

        Assert.True(gone);
        Assert.Equal(["hemp"], request.Sails.Select(static s => s.Cloth));
        Assert.Equal(shared.Sails, shared.Sails);
        Assert.False(shared.Sails.Remove(new Barkentine.UpdateRequest.SailsRow()));
    }

    [Fact]
    public void What_only_the_update_has_is_not_in_it()
    {
        var shared = typeof(Barkentine.IRequest).GetProperties().Select(static p => p.Name).ToList();

        Assert.NotNull(typeof(Barkentine.UpdateRequest).GetProperty("Version"));
        Assert.DoesNotContain("Version", shared);
        Assert.Contains("Paint", shared);
        Assert.Contains("Size", shared);
    }

    private static async Task<(string, int)> Kept(TestDatabase database, Guid id)
    {
        var stored = (await database.Load<Barkentine>(id, Token))!;
        return (stored.Name, stored.Masts);
    }

    private static string? Value(Rendered page, string selector) => page.Find(selector).Attribute("value");

    private static async Task<Guid> Stored(string name) => (await Barkentine.Create(new() { Name = name, Masts = 3, Paint = "red", Laden = false }, Token)).Id;

    private Task<TestDatabase> Started() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    private sealed class CreateForm : Component
    {
        private readonly Barkentine.CreateRequest _model = new();

        protected override Component? Render() => Form.Model(_model).OnSubmit(async r => await Barkentine.Create(r))[r => [.. Fields(r)]];
    }

    private sealed class UpdateForm(Guid id) : Component
    {
        private Query<Barkentine.UpdateRequest> Request => Query(() => Barkentine.UpdateRequest.Of(id));

        protected override Component? Render() => Form.Model(Request).OnSubmit(async r => await Barkentine.Update(id, r))[r => [.. Fields(r)]];
    }
}
