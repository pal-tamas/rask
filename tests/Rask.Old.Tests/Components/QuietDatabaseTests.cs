using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Rask.Core;
using Rask.Core.Messaging;
using Rask.Data;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>A gate on a main, fed by one hydrant.</summary>
public sealed partial class SluiceGate : Aggregate<SluiceGateId>
{
    private SluiceGate() { }

    /// <summary>Its name.</summary>
    public WaterMainName Name { get; private set; }

    /// <summary>What feeds it.</summary>
    public BelongsTo<Hydrant> Feed { get; private set; }

    /// <summary>A new gate.</summary>
    public static Task<SluiceGate> Create(CreateRequest r) => Create<SluiceGate>(r);

    /// <summary>Its name and its feed.</summary>
    public void Update(UpdateRequest r) => base.Update(r);
}

/// <summary>The gates in a table by the page, over the form of one of them and a pillbox that holds two hydrants.</summary>
public sealed partial class SluiceGatePage(SluiceGate.UpdateRequest model, SluiceGateId id, List<HydrantId> picked) : Component
{
    private Query<RowPage<SluiceGateRead>> Gates => Query(() => SluiceGate.Where(g => g.Name != null!).Paginate(1, 10));

    private Query<SluiceGateRead> Shown => Query(() => SluiceGate.Single(id));

    private Query<SluiceGateRead?> Any => Query(() => SluiceGate.Where(g => g.Id == id).FirstOrDefault());

    /// <summary>What the pillbox holds.</summary>
    internal List<HydrantId> Picked { get; set; } = picked;

    /// <inheritdoc />
    protected override Component? Render() =>
        Div[
            H1[Shown.Data?.Name.Value, Any.Data?.Name.Value],
            Ui.Table[Ui.TableRows[(Gates.Data?.Rows ?? []).Select(row => Ui.TableRow.Key(row.Id)[Ui.TableCell[row.Name.Value]])]],
            Ui.Form.Model(model).OnSubmit(r => SluiceGate.Update(id, r))[r => [
                Ui.Input.Bind(() => r.Name).Id("name").Label("Name"),
                Ui.Select.Bind(() => r.Feed).Id("feed").Label("Feed").Choices(Hydrant.Choices(h => h.Name)),
                Ui.Pillbox.Bind(() => Picked).Id("drains").Label("Drains").Choices(Hydrant.Choices(h => h.Name)),
                Ui.Button.Submit["Save"]
            ]]
        ];
}

/// <summary>
///     What Rask itself asks of the database for a page gives EF Core nothing to warn of: a warning an app cannot settle hides the
///     ones it can.
/// </summary>
public sealed class QuietDatabaseTests : IDisposable
{
    private readonly InMemorySqlite _store = new();
    private readonly List<string> _said = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => _store.Dispose();

    [Fact]
    public async Task A_page_of_pickers_a_table_and_a_form_is_read_and_saved_with_no_warning_of_EF_Core()
    {
        await using var database = await TestDatabase.Start(
            o => o.UseSqlite(_store.ConnectionString).LogTo(Heard, LogLevel.Warning), cancellationToken: Token);
        var (north, south) = (Hydrant.Named("North"), Hydrant.Named("South"));
        await north.Save(cancellationToken: Token);
        await south.Save(cancellationToken: Token);
        var gate = await SluiceGate.Create(new() { Name = "Old", Feed = north.Id }, Token);
        var page = Rendered.Render(new SluiceGatePage(await SluiceGate.UpdateRequest.Of(gate.Id, Token), gate.Id, [north.Id, south.Id]));
        await page.Settled();

        var drawn = page.Html;
        await page.On("#name").Change("New");
        await page.On("form").Submit();
        await page.Settled();

        Assert.Contains("North", drawn, StringComparison.Ordinal);
        Assert.Contains("South", drawn, StringComparison.Ordinal);
        Assert.Equal("New", (await SluiceGate.Single(gate.Id, Token)).Name.Value);
        lock (_said)
        {
            Assert.Empty(_said);
        }
    }

    private void Heard(string said)
    {
        lock (_said)
        {
            _said.Add(said);
        }
    }
}
