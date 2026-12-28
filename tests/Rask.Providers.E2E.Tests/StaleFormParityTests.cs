using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Testing;

#pragma warning disable RASK014 // the pages below are each a test's root, built with their pallet's id

namespace Rask.Providers.E2E.Tests;

using static Rask.Markup;

/// <summary>A layer of a pallet as its form gives it; <paramref name="Id" /> names a stored one, none a new one.</summary>
public sealed record FormPalletLayerSpec(Guid? Id, string Label);

/// <summary>A pallet a form changes, and a job sweeps and scans: what they write, the form never shows.</summary>
public sealed partial class FormPallet : Aggregate<int>
{
    internal const string OneAtATime = "A pallet is relabelled or swept, never both at once.";

    private FormPallet() { } // EF materialization

    /// <summary>How many of the next relabellings find the pallet swept by somebody else between their read and their write.</summary>
    internal static int Raced { get; set; }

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

    public string Holder { get; private set; } = "nobody";

    // Named unlike what it sets, so neither its form nor its request can read who holds the pallet.
    public void HandOver(string to) => Holder = to;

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
        if (Raced > 0 && changed.Has(() => Label))
        {
            Raced--;
            Task swept;
            using (ExecutionContext.SuppressFlow())
            {
                swept = Task.Run(() => FormPallet.Sweep(Id));
            }

            await swept;
        }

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
///     A generated form (<c>Form.For(X.Change, id)</c>), and a form of the page's own over the entry's request
///     (<c>Form.Model(query).OnSubmit(r =&gt; X.Change(id, r))</c>), submitted after its aggregate was saved elsewhere, on every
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
    public async Task A_pallet_somebody_else_handed_over_is_not_handed_back_unsaid_by_a_form_started_with_who_gets_it()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (afterTheFirst, afterTheSecond) = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(new HandOverPage(id));
            await FormPallet.HandOver(id, "them", Ct);

            await page.On("form").Submit();
            var first = (await FormPallet.Find(id, Ct)).Holder;
            await page.On("form").Submit();

            return (first, (await FormPallet.Find(id, Ct)).Holder);
        });

        Assert.Equal(("them", "us"), (afterTheFirst, afterTheSecond));
        toasts.Shown(ShownWrites.Message).Once();
    }

    [Fact]
    public async Task A_pallet_somebody_else_handed_over_is_not_handed_back_unsaid_by_a_request_the_page_set_who_gets_it_on()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (afterTheFirst, afterTheSecond) = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(new HandOverRequestPage(id));
            await FormPallet.HandOver(id, "them", Ct);

            await page.On("form").Submit();
            var first = (await FormPallet.Find(id, Ct)).Holder;
            await page.On("form").Submit();

            return (first, (await FormPallet.Find(id, Ct)).Holder);
        });

        Assert.Equal(("them", "us"), (afterTheFirst, afterTheSecond));
        toasts.Shown(ShownWrites.Message).Once();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_pallet_somebody_else_handed_over_is_not_deleted_unsaid_beside_a_form_that_shows_another_holder(bool request)
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (afterTheFirst, afterTheSecond) = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(request ? new HandOverRequestPage(id) : new HandOverPage(id));
            await FormPallet.HandOver(id, "them", Ct);

            await page.Click("Delete");
            var first = (await FormPallet.FindOrDefault(id, Ct))?.Holder;
            await page.Click("Delete");

            return (first, await FormPallet.FindOrDefault(id, Ct));
        });

        Assert.Equal("them", afterTheFirst);
        Assert.Null(afterTheSecond);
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

    [Fact]
    public async Task A_delete_beside_the_form_of_a_pallet_only_a_job_wrote_meanwhile_deletes_it_on_the_first_press()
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
            await page.Click("Delete");

            return await FormPallet.FindOrDefault(id, Ct);
        });

        Assert.Null(stored);
        toasts.Shown(ShownWrites.Message).Never();
    }

    [Fact]
    public async Task A_delete_is_judged_by_the_form_and_not_by_the_list_behind_it_that_read_the_change_already()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (afterTheFirst, afterTheSecond) = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(new ListedPalletPage(id));
            await Changed(id, label: "Theirs", layer: "Bottom");
            page.Render();
            await page.Settled();
            Assert.Equal(("Theirs", "A"), (page.TextOf("#listed"), page.Find("#label").Attribute("value")));

            await page.Click("Delete");
            var first = (await FormPallet.FindOrDefault(id, Ct))?.Label;
            await page.Click("Delete");

            return (first, await FormPallet.FindOrDefault(id, Ct));
        });

        Assert.Equal("Theirs", afterTheFirst);
        Assert.Null(afterTheSecond);
        toasts.Shown(ShownWrites.Message).Once();
    }

    [Fact]
    public async Task A_save_after_a_refused_delete_is_not_told_the_same_change_again()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var stored = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(id);
            await Changed(id, label: "Theirs", layer: "Bottom");
            await page.On("#label").Change("Mine");
            await page.Click("Delete");

            await page.On("form").Submit();

            return await FormPallet.Find(id, Ct);
        });

        Assert.Equal("Mine", stored.Label);
        toasts.Shown(ShownWrites.Message).Once();
    }

    [Fact]
    public async Task A_delete_beside_a_request_of_a_pallet_only_a_job_wrote_meanwhile_deletes_it_on_the_first_press()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var stored = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(new PalletRequestPage(id));
            await FormPallet.Sweep(id, Ct);
            await FormPallet.Scan(id, Ct);

            await page.On("#label").Change("Mine");
            await page.Click("Delete");

            return await FormPallet.FindOrDefault(id, Ct);
        });

        Assert.Null(stored);
        toasts.Shown(ShownWrites.Message).Never();
    }

    [Fact]
    public async Task A_delete_beside_a_request_of_a_pallet_somebody_changed_meanwhile_is_refused_once_and_then_deletes_it()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (afterTheFirst, afterTheSecond) = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(new PalletRequestPage(id));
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

    [Fact]
    public async Task A_request_is_saved_on_the_first_press_when_only_what_it_never_holds_was_written_meanwhile()
    {
        RequireServer();
        using var toasts = Toast.Fake();
        var form = default(PalletRequestPage);

        var stored = await OnTheSurface(async () =>
        {
            var id = await Made();
            form = new PalletRequestPage(id);
            var page = await Opened(form);
            await FormPallet.Sweep(id, Ct);
            await FormPallet.Scan(id, Ct);

            await page.On("#label").Change("Mine");
            await page.On("form").Submit();

            return await FormPallet.Find(id, Ct);
        });

        Assert.Equal(("Mine", 10, 1, 4), (stored.Label, stored.Weight, stored.Sweeps, stored.Version.Value));
        Assert.Equal(("Bottom", 1), (Assert.Single(stored.Layers).Label, stored.Layers[0].Scans));
        Assert.Equal((1, 1), (form!.Runs, form.Saves));
        toasts.Shown(ShownWrites.Message).Never();
        toasts.Shown(StaleWrite.Message).Never();
    }

    [Fact]
    public async Task What_somebody_else_saved_in_a_member_of_the_request_is_not_overwritten_by_the_first_press_and_is_by_the_second()
    {
        RequireServer();
        using var toasts = Toast.Fake();
        var form = default(PalletRequestPage);

        var (afterTheFirst, typed, savedByTheFirst, afterTheSecond) = await OnTheSurface(async () =>
        {
            var id = await Made();
            form = new PalletRequestPage(id);
            var page = await Opened(form);
            await Changed(id, label: "Theirs", layer: "Bottom");

            await page.On("#label").Change("Mine");
            await page.On("form").Submit();
            var first = (await FormPallet.Find(id, Ct)).Label;
            var (kept, saves) = (page.Find("#label").Attribute("value"), form.Saves);
            await page.On("form").Submit();

            return (first, kept, saves, (await FormPallet.Find(id, Ct)).Label);
        });

        Assert.Equal(("Theirs", "Mine", 0, "Mine"), (afterTheFirst, typed, savedByTheFirst, afterTheSecond));
        Assert.Equal((2, 1), (form!.Runs, form.Saves));
        toasts.Shown(ShownWrites.Message).Once();
    }

    [Fact]
    public async Task A_row_of_the_request_somebody_else_changed_is_not_overwritten_by_a_press_that_changed_another_member()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var stored = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(new PalletRequestPage(id));
            await Changed(id, label: "A", layer: "Theirs");

            await page.On("#label").Change("Mine");
            await page.On("form").Submit();

            return await FormPallet.Find(id, Ct);
        });

        Assert.Equal(("A", "Theirs"), (stored.Label, Assert.Single(stored.Layers).Label));
        toasts.Shown(ShownWrites.Message).Once();
    }

    [Fact]
    public async Task A_request_whose_row_was_deleted_meanwhile_says_so_at_every_press_and_saves_nothing()
    {
        RequireServer();
        using var toasts = Toast.Fake();
        var form = default(PalletRequestPage);

        var stored = await OnTheSurface(async () =>
        {
            var id = await Made();
            form = new PalletRequestPage(id);
            var page = await Opened(form);
            await FormPallet.Delete(id, Ct);

            await page.On("#label").Change("Mine");
            await page.On("form").Submit();
            await page.On("form").Submit();

            return await FormPallet.FindOrDefault(id, Ct);
        });

        Assert.Null(stored);
        Assert.Equal((2, 0), (form!.Runs, form.Saves));
        Assert.Equal(2, toasts.Shown(ShownWrites.DeletedMeanwhileMessage).Count);
    }

    [Fact]
    public async Task A_request_refused_in_a_transaction_of_the_page_that_is_rolled_back_is_saved_by_the_next_press()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (afterTheFirst, afterTheSecond) = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(new PalletRequestPage(id) { SweepsAtFirst = true });
            await Changed(id, label: "Theirs", layer: "Bottom");

            await page.On("#label").Change("Mine");
            await page.On("form").Submit();
            var first = await FormPallet.Find(id, Ct);
            await page.On("form").Submit();

            return (first, await FormPallet.Find(id, Ct));
        });

        Assert.Equal(("Theirs", 0), (afterTheFirst.Label, afterTheFirst.Sweeps));
        Assert.Equal(("Mine", 0), (afterTheSecond.Label, afterTheSecond.Sweeps));
        toasts.Shown(ShownWrites.Message).Once();
    }

    [Fact]
    public async Task A_name_saved_between_the_refused_transaction_and_the_next_press_is_not_overwritten_by_it()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var stored = await OnTheSurface(async () =>
        {
            var id = await Made();
            var page = await Opened(new PalletRequestPage(id) { SweepsAtFirst = true });
            await Changed(id, label: "Theirs", layer: "Bottom");
            await page.On("#label").Change("Mine");
            await page.On("form").Submit();

            // The refused press had swept the pallet in the transaction it lost: this save takes the version that sweep had.
            await Changed(id, label: "Theirs, again", layer: "Bottom");
            await page.On("form").Submit();

            return await FormPallet.Find(id, Ct);
        });

        Assert.Equal(("Theirs, again", 0), (stored.Label, stored.Sweeps));
        Assert.Equal(2, toasts.Shown(ShownWrites.Message).Count);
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

    private static Task<Rendered> Opened(int id) => Opened(new PalletPage(id));

    // The form once it has read its pallet, as a live session draws it once the read lands.
    private protected static async Task<Rendered> Opened(Component form)
    {
        var page = Rendered.Render(form);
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

    // A form whose one field is started by the page, as it cannot be read off the pallet.
    private sealed class HandOverPage(int id) : Component
    {
        protected override Component? Render() =>
            Form.For(FormPallet.HandOver, id).Starting(f => f.To = "us")[f => [
                Input.Bind(() => f.To).Id("label"),
                Button["Save"],
                Button.Type(ButtonType.Button).OnClick(() => FormPallet.Delete(id))["Delete"],
            ]];
    }

    // The same over the step's request, set by the page once it is read.
    private sealed class HandOverRequestPage(int id) : Component
    {
        private Query<FormPallet.HandOverRequest> Model => Query(() => Started());

        protected override Component? Render() =>
            Form.Model(Model).OnSubmit(r => FormPallet.HandOver(id, r))[r => [
                Input.Bind(() => r.To).Id("label"),
                Button["Save"],
                Button.Type(ButtonType.Button).OnClick(() => FormPallet.Delete(id))["Delete"],
            ]];

        private async Task<FormPallet.HandOverRequest> Started()
        {
            var request = await FormPallet.HandOverRequest.Of(id);
            request.To = "us";
            return request;
        }
    }

    // The form over a list that shows its pallet too.
    private sealed class ListedPalletPage(int id) : Component
    {
        private Query<FormPallet?> Listed => Query(() => FormPallet.FindOrDefault(id));

        protected override Component? Render() => Div[
            P.Id("listed")[Listed.Data?.Label ?? "none"],
            Form.For(FormPallet.Change, id)[f => [Input.Bind(() => f.Label).Id("label"), Button["Save"]]],
            Button.Type(ButtonType.Button).OnClick(() => FormPallet.Delete(id))["Delete"]
        ];
    }

    // The app's own handler: how often it ran, and how often it got past the entry.
    private protected sealed class PalletRequestPage(int id) : Component
    {
        private Query<FormPallet.ChangeRequest> Model => Query(() => FormPallet.ChangeRequest.Of(id));

        internal bool SweepsAtFirst { get; init; }

        internal int Runs { get; private set; }

        internal int Saves { get; private set; }

        protected override Component? Render() =>
            Form.Model(Model).OnSubmit(Save)[r => [
                Input.Bind(() => r.Label).Id("label"),
                Button["Save"],
                Button.Type(ButtonType.Button).OnClick(() => FormPallet.Delete(id))["Delete"],
            ]];

        private async Task Save(FormPallet.ChangeRequest request)
        {
            Runs++;
            if (SweepsAtFirst && Runs == 1)
            {
                await Db.Transaction(async () =>
                {
                    await FormPallet.Sweep(id, (await FormPallet.Find(id)).Version);
                    await FormPallet.Change(id, request);
                });
            }
            else
            {
                await FormPallet.Change(id, request);
            }

            Saves++;
        }
    }
}

/// <summary>
///     The same where a save can land between an entry's read and its write. On SQLite none can: a <c>Db.Transaction</c>
///     holds the database's one write lock from its start.
/// </summary>
public abstract class RacedStaleFormParityTests(ProviderLeg leg) : StaleFormParityTests(leg)
{
    [Fact]
    public async Task A_request_whose_pallet_is_swept_between_the_entrys_read_and_its_write_is_saved_on_the_same_press()
    {
        RequireServer();
        using var toasts = Toast.Fake();
        var form = default(PalletRequestPage);

        var stored = await OnTheSurface(async () =>
        {
            var pallet = FormPallet.Of("A", "Bottom");
            await pallet.Save(cancellationToken: Ct);
            form = new PalletRequestPage(pallet.Id);
            var page = await Opened(form);
            await page.On("#label").Change("Mine");
            FormPallet.Raced = 3;

            await page.On("form").Submit();

            return await FormPallet.Find(pallet.Id, Ct);
        });

        Assert.Equal(("Mine", 3), (stored.Label, stored.Sweeps));
        Assert.Equal((1, 1), (form!.Runs, form.Saves));
        toasts.Shown(ShownWrites.Message).Never();
        toasts.Shown(StaleWrite.Message).Never();
    }

    [Fact]
    public async Task A_pallet_swept_at_every_try_is_told_to_the_reader_rather_than_raced_for_ever()
    {
        RequireServer();
        using var toasts = Toast.Fake();
        var form = default(PalletRequestPage);

        var stored = await OnTheSurface(async () =>
        {
            var pallet = FormPallet.Of("A", "Bottom");
            await pallet.Save(cancellationToken: Ct);
            form = new PalletRequestPage(pallet.Id);
            var page = await Opened(form);
            await page.On("#label").Change("Mine");
            FormPallet.Raced = int.MaxValue;
            try
            {
                await page.On("form").Submit();
            }
            finally
            {
                FormPallet.Raced = 0;
            }

            return await FormPallet.Find(pallet.Id, Ct);
        });

        Assert.Equal("A", stored.Label);
        Assert.Equal((1, 0), (form!.Runs, form.Saves));
        toasts.Shown(ShownWrites.Message).Once();
    }
}

[Collection(SqlServerCollection.Name)]
public sealed class SqliteStaleFormParityTests() : StaleFormParityTests(ProviderLeg.Sqlite("stale-forms"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerStaleFormParityTests() : RacedStaleFormParityTests(ProviderLeg.SqlServer("rask_e2e_stale_forms"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresStaleFormParityTests() : RacedStaleFormParityTests(ProviderLeg.Postgres(FormPalletDbContext.Schema));
