using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Data;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>A berth's name.</summary>
public sealed partial record BerthName(string Value) : Text(Value, MaxLength: 40);

/// <summary>How long a berth is, in metres.</summary>
public sealed partial record BerthLength(decimal Value) : Number(Value, Min: 1);

/// <summary>Where a berth is: the quay and the number on it.</summary>
public sealed partial record BerthPlace(string Quay, int Number) : Value;

/// <summary>A berth, whose name, place and length must all be given.</summary>
public sealed partial class Berth : Aggregate<int>
{
    /// <summary>What a berth shorter than it is deep is told, under its depth.</summary>
    public const string DeeperThanLong = "A berth is longer than it is deep.";

    private Berth() { }

    /// <summary>Its name.</summary>
    public BerthName Name { get; private set; }

    /// <summary>Where it is.</summary>
    public BerthPlace Place { get; private set; }

    /// <summary>Its length.</summary>
    public BerthLength Length { get; private set; }

    /// <summary>Its depth.</summary>
    public BerthLength Depth { get; private set; }

    public static Task<Berth> Create(CreateRequest r) => Create<Berth>(r);

    public void Update(UpdateRequest r) => base.Update(r);

#pragma warning disable S1144 // found by convention: the generated domain rules reach it, as every save asks it
    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (Depth.Value > Length.Value)
        {
            yield return Problem.At(Depth, DeeperThanLong);
        }
    }
#pragma warning restore S1144
}

/// <summary>A new berth's form.</summary>
public sealed partial class BerthCreatePage : Component
{
    private readonly Berth.CreateRequest Model = new();

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Form.Model(Model).OnSubmit(r => Berth.Create(r))[r => [
            Ui.Input.Bind(() => r.Name).Id("name").Label("Name"),
            Ui.Input.Bind(() => r.Place.Quay).Id("quay").Label("Quay"),
            Ui.Input.Bind(() => r.Place.Number).Id("number").Label("Number"),
            Ui.Input.Bind(() => r.Length).Id("length").Label("Length"),
            Ui.Input.Bind(() => r.Depth).Id("depth").Label("Depth"),
            Ui.Button.Submit["Save"]
        ]];
}

/// <summary>A stored berth's form, its request read by a query.</summary>
public sealed partial class BerthUpdatePage(int id) : Component
{
    private Query<Berth.UpdateRequest> Model => Query(() => Berth.UpdateRequest.Of(id));

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Form.Model(Model).OnSubmit(r => Berth.Update(id, r))[r => [
            Ui.Input.Bind(() => r.Name).Id("name").Label("Name"),
            Ui.Input.Bind(() => r.Length).Id("length").Label("Length"),
            Ui.Input.Bind(() => r.Depth).Id("depth").Label("Depth"),
            Ui.Button.Submit["Save"]
        ]];
}

/// <summary>
///     The kit's form over a real entry, whose dry run answers for the whole request as each field is left: a field nobody
///     has been to says nothing until it is left or the form is submitted.
/// </summary>
public sealed class UiRequestFormUntouchedTests : IDisposable
{
    private readonly InMemorySqlite _store = new();

    /// <inheritdoc />
    public void Dispose() => _store.Dispose();

    [Fact]
    public async Task Leaving_the_first_field_of_a_new_form_marks_no_other_and_the_submit_marks_them_all()
    {
        await using var database = await StartAsync();
        var page = Rendered.Render(new BerthCreatePage());

        await page.On("#name").Change("North");
        var asLeft = Invalid(page);
        await page.On("form").Submit();

        Assert.Empty(asLeft);
        Assert.Equal(["quay", "number", "length", "depth"], Invalid(page));
        Assert.Equal(0, await database.Context.Set<Berth>().CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_new_form_filled_field_by_field_says_nothing_on_the_way_and_is_saved()
    {
        await using var database = await StartAsync();
        var page = Rendered.Render(new BerthCreatePage());
        var said = new List<string?>();

        foreach (var (field, typed) in new[] { ("#name", "North"), ("#quay", "A"), ("#number", "4"), ("#length", "30"), ("#depth", "6") })
        {
            await page.On(field).Change(typed);
            said.AddRange(Invalid(page));
        }

        await page.On("form").Submit();

        Assert.Empty(said);
        Assert.Equal("North", (await database.Context.Set<Berth>().SingleAsync(TestContext.Current.CancellationToken)).Name.Value);
    }

    [Fact]
    public async Task A_member_of_a_group_left_empty_after_typing_is_required_and_the_one_beside_it_waits()
    {
        await using var database = await StartAsync();
        var page = Rendered.Render(new BerthCreatePage());

        await page.On("#quay").Change("A");
        await page.On("#quay").Change("");

        Assert.Equal(["quay"], Invalid(page));
    }

    [Fact]
    public async Task An_edit_form_tells_of_the_field_left_and_the_submit_of_the_field_its_rule_is_about()
    {
        await using var database = await StartAsync();
        var berth = await Berth.Create(
            new() { Name = "North", Place = new() { Quay = "A", Number = 4 }, Length = 30, Depth = 6 }, TestContext.Current.CancellationToken);
        var page = Rendered.Render(new BerthUpdatePage(berth.Id));
        await page.Settled();

        await page.On("#length").Change("5");
        var asLeft = Invalid(page);
        await page.On("form").Submit();
        var submitted = Invalid(page);
        await page.On("#length").Change("");

        Assert.Empty(asLeft);
        Assert.Equal(["depth"], submitted);
        Assert.Contains("length", Invalid(page));
    }

    private static string?[] Invalid(Rendered page) =>
        [.. page.FindAll("input[aria-invalid=\"true\"]").Select(static field => field.Id)];

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
}
