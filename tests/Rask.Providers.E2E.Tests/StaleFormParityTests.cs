using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Components;
using Rask.Core.Messaging;
using Rask.Testing;

#pragma warning disable RASK014 // the pages below are each a test's root, built with their pallet's id

namespace Rask.Providers.E2E.Tests;

using static Rask.Markup;

/// <summary>A layer of a pallet as its form gives it; <paramref name="Id" /> names a stored one, none a new one.</summary>
public sealed record FormPalletLayerSpec(Guid? Id, string Label);

/// <summary>A pallet a form changes, and a job sweeps and scans: what they write, the form never shows.</summary>
public sealed class FormPallet : Aggregate<int>
{
    internal const string OneAtATime = "A pallet is relabelled or swept, never both at once.";

    private FormPallet() { } // EF materialization

    public string Label { get; private set; } = "";

    public int Weight { get; private set; }

    public int Sweeps { get; private set; }

    public HasMany<FormPalletLayer> Layers { get; } = [];

    internal static FormPallet Of(string label, string layer)
    {
        var pallet = new FormPallet { Label = label, Weight = 10 };
        pallet.Layers.Add(FormPalletLayer.For(new FormPalletLayerSpec(null, layer)));
        return pallet;
    }

    public void Change(string label, int weight, IReadOnlyList<FormPalletLayerSpec> layers)
    {
        (Label, Weight) = (label, weight);
        Layers.Set(layers, static s => s.Id, FormPalletLayer.For, static (layer, spec) => layer.Take(spec));
    }

    public void Sweep() => Sweeps++;

    public void Scan()
    {
        foreach (var layer in Layers)
        {
            layer.Scan();
        }
    }

    public new void Delete() => base.Delete();

    // Told what the save changes from what is stored now: a form tried again over the swept pallet must not look as if it swept.
    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)
    {
        if (changed.Has(() => Label) && changed.Has(() => Sweeps))
        {
            yield return Problem.Whole(OneAtATime);
        }
    }
}

public sealed class FormPalletLayer : Entity<Guid>
{
    private FormPalletLayer() { } // EF materialization

    public string Label { get; private set; } = "";

    public int Scans { get; private set; }

    internal static FormPalletLayer For(FormPalletLayerSpec spec)
    {
        var layer = new FormPalletLayer();
        layer.Take(spec);
        return layer;
    }

    internal void Take(FormPalletLayerSpec spec) => Label = spec.Label;

    internal void Scan() => Scans++;
}

public sealed class FormPalletDbContext(DbContextOptions<FormPalletDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_stale_forms";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<FormPallet>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     A generated form (<c>Form.For(X.Change, id)</c>) submitted after its aggregate was saved elsewhere, on every
///     provider: saved at once when nothing it shows changed, refused once — nothing overwritten, nothing typed lost —
///     when something did.
/// </summary>
public abstract class StaleFormParityTests(ProviderLeg leg) : ParityTests<FormPalletDbContext>(leg)
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private protected override FormPalletDbContext Open() => Leg.Open<FormPalletDbContext>(o => new FormPalletDbContext(o));

    [Fact]
    public async Task A_form_is_saved_on_the_first_press_when_only_what_it_never_shows_was_written_meanwhile()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var stored = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(id);
            await FormPallet.Sweep(id, Ct);
            await FormPallet.Scan(id, Ct);

            await page.On("#label").Change("Mine");
            await page.On("form").Submit();

            return await FormPallet.Find(id, Ct);
        });

        Assert.Equal(("Mine", 10, 1, 4), (stored.Label, stored.Weight, stored.Sweeps, stored.Version.Value));
        Assert.Equal(("Bottom", 1), (Assert.Single(stored.Layers).Label, stored.Layers[0].Scans));
        toasts.Shown(ShownWrites.Message).Never();
        toasts.Shown(StaleWrite.Message).Never();
        toasts.Shown("Pallet saved.").Once();
    }

    [Fact]
    public async Task What_somebody_else_saved_in_a_field_the_form_shows_is_not_overwritten_by_the_first_press_and_is_by_the_second()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (afterTheFirst, typed, afterTheSecond) = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(id);
            await Changed(id, label: "Theirs", layer: "Bottom");

            await page.On("#label").Change("Mine");
            await page.On("form").Submit();
            var first = (await FormPallet.Find(id, Ct)).Label;
            var kept = page.Find("#label").Attribute("value");
            toasts.Shown("Pallet saved.").Never();
            await page.On("form").Submit();

            return (first, kept, (await FormPallet.Find(id, Ct)).Label);
        });

        Assert.Equal(("Theirs", "Mine", "Mine"), (afterTheFirst, typed, afterTheSecond));
        toasts.Shown(ShownWrites.Message).Once();
        toasts.Shown("Pallet saved.").Once();
    }

    [Fact]
    public async Task A_row_somebody_else_changed_is_not_overwritten_by_a_press_that_changed_another_field()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var stored = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(id);
            await Changed(id, label: "A", layer: "Theirs");

            await page.On("#label").Change("Mine");
            await page.On("form").Submit();

            return await FormPallet.Find(id, Ct);
        });

        Assert.Equal(("A", "Theirs"), (stored.Label, Assert.Single(stored.Layers).Label));
        toasts.Shown(ShownWrites.Message).Once();
    }

    [Fact]
    public async Task A_form_whose_row_was_deleted_meanwhile_says_so_at_every_press_and_saves_nothing()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var stored = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(id);
            await FormPallet.Delete(id, Ct);

            await page.On("#label").Change("Mine");
            await page.On("form").Submit();
            await page.On("form").Submit();

            return await FormPallet.FindOrDefault(id, Ct);
        });

        Assert.Null(stored);
        Assert.Equal(2, toasts.Shown(ShownWrites.DeletedMeanwhileMessage).Count);
        toasts.Shown("Pallet saved.").Never();
    }

    [Fact]
    public async Task A_delete_beside_the_form_of_a_pallet_somebody_changed_meanwhile_is_refused_once_and_then_deletes_it()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (afterTheFirst, afterTheSecond) = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(id);
            await Changed(id, label: "Theirs", layer: "Bottom");

            await page.Click("Delete");
            var first = (await FormPallet.FindOrDefault(id, Ct))?.Label;
            await page.Click("Delete");

            return (first, await FormPallet.FindOrDefault(id, Ct));
        });

        Assert.Equal("Theirs", afterTheFirst);
        Assert.Null(afterTheSecond);
        toasts.Shown(ShownWrites.Message).Once();
    }

    private static async Task<int> Made()
    {
        var pallet = FormPallet.Of("A", "Bottom");
        await pallet.Save(cancellationToken: Ct);
        return pallet.Id;
    }

    // Another person's save, from a screen of their own.
    private static async Task Changed(int id, string label, string layer)
    {
        var pallet = await FormPallet.Find(id, Ct);
        await FormPallet.Change(id, label, pallet.Weight, [new FormPalletLayerSpec(pallet.Layers[0].Id, layer)], Ct);
    }

    // The form once it has read its pallet, as a live session draws it once the read lands.
    private static async Task<Rendered> Opened(int id)
    {
        var page = Rendered.Render(new PalletPage(id));
        var deadline = DateTimeOffset.UtcNow + Patience;
        while (!page.Exists("#label"))
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The form never showed what it read: " + page.Html);
            await Task.Delay(20, Ct);
            page.Render();
        }

        return page;
    }

    private sealed class PalletPage(int id) : Component
    {
        protected override Component? Render() =>
            Form.For(FormPallet.Change, id).Saved("Pallet saved.")[f => [
                Input.Bind(() => f.Label).Id("label"),
                Button["Save"],
                Button.Type(ButtonType.Button).OnClick(() => FormPallet.Delete(id))["Delete"],
            ]];
    }
}

[Collection(SqlServerCollection.Name)]
public sealed class SqliteStaleFormParityTests() : StaleFormParityTests(ProviderLeg.Sqlite("stale-forms"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerStaleFormParityTests() : StaleFormParityTests(ProviderLeg.SqlServer("rask_e2e_stale_forms"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresStaleFormParityTests() : StaleFormParityTests(ProviderLeg.Postgres(FormPalletDbContext.Schema));
