using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Data;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>A club boat whose motto starts where its generated request cannot, a value worked out each time; its cover, a constant, where it can.</summary>
public sealed partial class ClubBoat : Aggregate<int>
{
    /// <summary>What an insured boat with no motto is told, under Motto.</summary>
    public const string MottoMissing = "An insured boat sails under a motto.";

    private ClubBoat() { }

    /// <summary>The boat's name.</summary>
    public string Name { get; private set; } = "";

    /// <summary>What it sails under.</summary>
    public string? Motto { get; private set; } = Starts.Motto;

    /// <summary>Whether it is insured.</summary>
    public bool Insured { get; private set; } = true;

    public static Task<ClubBoat> Create(CreateRequest r) => Create<ClubBoat>(r);

#pragma warning disable S1144 // found by convention: the generated domain rules reach it, as every save asks it
    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (Insured && Motto is null)
        {
            yield return Problem.At(Motto, MottoMissing);
        }
    }
#pragma warning restore S1144

    private static class Starts
    {
        public static string Motto => "Onward";
    }
}

/// <summary>
///     A form over a request, or over the entry that takes it, whose aggregate starts a member where the request cannot say it: the field is drawn empty, a
///     field left alone keeps the aggregate's value, and one the reader emptied is written empty.
/// </summary>
[Collection(AggregateEditorCollection.Name)]
public sealed class UnsaidStartFormTests : IDisposable
{
    private readonly InMemorySqlite _store = new();

    public void Dispose() => _store.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_field_left_alone_is_drawn_empty_and_a_box_ticked_and_both_are_saved_as_the_aggregate_starts_them(bool overEntry)
    {
        await using var database = await StartAsync();
        var page = Rendered.Render(overEntry ? (Component)new ClubBoatEntryForm() : new ClubBoatForm());
        var (motto, insured) = (page.Find("#motto").Attribute("value"), page.Find("#insured").Attribute("checked"));

        await page.On("#name").Change("Triton");
        await page.On("form").Submit();

        Assert.True(string.IsNullOrEmpty(motto));
        Assert.NotNull(insured);
        Assert.Equal([("Triton", "Onward", true)], await BoatsAsync(database));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_field_the_reader_emptied_is_tried_and_written_empty(bool overEntry)
    {
        await using var database = await StartAsync();
        var page = Rendered.Render(overEntry ? (Component)new ClubBoatEntryForm() : new ClubBoatForm());

        await page.On("#name").Change("Triton");
        await page.On("#motto").Change("Homeward");
        await page.On("#motto").Change("");
        await page.On("form").Submit();

        Assert.Equal(ClubBoat.MottoMissing, page.TextOf("#motto-error"));
        Assert.Empty(await BoatsAsync(database));
    }

    private static async Task<List<(string Name, string? Motto, bool Insured)>> BoatsAsync(TestDatabase database) =>
        (await database.Context.Set<ClubBoat>().ToListAsync(TestContext.Current.CancellationToken)).ConvertAll(static b => (b.Name, b.Motto, b.Insured));

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);

    // The same fields over the entry itself, whose form hands it a request.
    private sealed class ClubBoatEntryForm : Component
    {
        protected override Component? Render() =>
            Form.For(ClubBoat.Create)[f => [
                Ui.Input.Bind(() => f.Name).Label("Name").Id("name"),
                Ui.Input.Bind(() => f.Motto).Label("Motto").Id("motto"),
                Input.Bind(() => f.Insured).Id("insured"),
                Ui.Button.Submit["Save"]
            ]];
    }

    private sealed class ClubBoatForm : Component
    {
        private readonly ClubBoat.CreateRequest _model = new();

        protected override Component? Render() =>
            Ui.Form.Model(_model).OnSubmit(r => ClubBoat.Create(r))[r => [
                Ui.Input.Bind(() => r.Name).Label("Name").Id("name"),
                Ui.Input.Bind(() => r.Motto).Label("Motto").Id("motto"),
                Input.Bind(() => r.Insured).Id("insured"),
                Ui.Button.Submit["Save"]
            ]];
    }
}
