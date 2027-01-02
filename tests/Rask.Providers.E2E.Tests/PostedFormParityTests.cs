using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Providers.E2E.Tests;

using static Rask.Markup;

/// <summary>Which pallet the page shows.</summary>
/// <param name="Id">Its id.</param>
public sealed record PostedPallet(int Id);

/// <summary>A form over a pallet's request, served by a host of its own.</summary>
public sealed partial class PostedPalletApp(PostedPallet shown) : Component
{
    private Query<FormPallet.ChangeRequest> Model => Query(() => FormPallet.ChangeRequest.Of(shown.Id));

    protected override Component? HeadAssets => Markup.Title["pallet"];

    protected override string? HtmlLang => null;

    protected override Component? Render() => Main[
        H1["A pallet"],
        Form.Model(Model).OnSubmit(r => FormPallet.Change(shown.Id, r)).Id("pallet")[r => [
            Input.Bind(() => r.Label),
            Input.Bind(() => r.Weight),
            Button.Type(ButtonType.Submit)["Save"]]]];
}

/// <summary>
///     A form a browser without script sends, over a stored row, on every provider: what somebody else saved since the page was drawn is not overwritten, and the next
///     press goes through.
/// </summary>
public abstract class PostedFormParityTests(ProviderLeg leg) : ParityTests<FormPalletDbContext>(leg)
{
    private protected override FormPalletDbContext Open() => Leg.Open<FormPalletDbContext>(o => new FormPalletDbContext(o));

    [Fact]
    public async Task A_posted_form_over_a_row_somebody_changed_is_refused_once_and_then_saved()
    {
        RequireServer();

        var (refused, typed, kept, saved, stored) = await OnTheSurface(async () =>
        {
            var pallet = FormPallet.Of("A", "Bottom");
            await pallet.Save(cancellationToken: Ct);
            using var host = RaskTestHost.Create<PostedPalletApp>(services => services.AddSingleton(new PostedPallet(pallet.Id)));
            var form = (await ServedPage.OpenAsync(host, "/"))["pallet"].Set("Label", "Mine");
            var theirs = await FormPallet.ChangeRequest.Of(pallet.Id, Ct);
            theirs.Label = "Theirs";
            await FormPallet.Change(pallet.Id, theirs, cancellationToken: Ct);

            using var first = await ServedPage.SendAsync(host, "/", form);
            var page = await ServedPage.ReadAsync(first);
            var between = (await FormPallet.Find(pallet.Id, Ct)).Label;
            using var second = await ServedPage.SendAsync(host, "/", page["pallet"]);

            return (first.StatusCode, page["pallet"]["Label"], between, second.StatusCode, await FormPallet.Find(pallet.Id, Ct));
        });

        Assert.Equal((HttpStatusCode.Conflict, "Mine", "Theirs"), (refused, typed, kept));
        Assert.Equal((HttpStatusCode.SeeOther, "Mine"), (saved, stored.Label));
    }

    [Fact]
    public async Task A_posted_form_over_a_row_nobody_touched_is_saved_once_however_often_it_is_sent()
    {
        RequireServer();

        var (answers, stored, version) = await OnTheSurface(async () =>
        {
            var pallet = FormPallet.Of("A", "Bottom");
            await pallet.Save(cancellationToken: Ct);
            var before = (await FormPallet.Find(pallet.Id, Ct)).Version.Value;
            using var host = RaskTestHost.Create<PostedPalletApp>(services => services.AddSingleton(new PostedPallet(pallet.Id)));
            var form = (await ServedPage.OpenAsync(host, "/"))["pallet"].Set("Label", "Mine").Set("Weight", "25");

            var both = await Task.WhenAll(ServedPage.SendAsync(host, "/", form), ServedPage.SendAsync(host, "/", form));
            var after = await FormPallet.Find(pallet.Id, Ct);
            return (both.Select(static answer => answer.StatusCode).ToArray(), after, after.Version.Value - before);
        });

        Assert.Equal([HttpStatusCode.SeeOther, HttpStatusCode.SeeOther], answers);
        Assert.Equal(("Mine", 25, 1), (stored.Label, stored.Weight, version));
    }
}

/// <summary>On a SQLite file.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SqlitePostedFormParityTests() : PostedFormParityTests(ProviderLeg.Sqlite("posted-forms"));

/// <summary>On SQL Server.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SqlServerPostedFormParityTests() : PostedFormParityTests(ProviderLeg.SqlServer("rask_e2e_posted_forms"));

/// <summary>On PostgreSQL.</summary>
[Collection(PostgresCollection.Name)]
public sealed class PostgresPostedFormParityTests() : PostedFormParityTests(ProviderLeg.Postgres(FormPalletDbContext.Schema));
