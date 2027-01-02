using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Messaging;
using Rask.Core.Querying;
using Rask.Testing;

#pragma warning disable RASK014 // the page is the test's root, built with its galleons' ids

namespace Rask.Data.Tests;

using static Rask.Markup;

/// <summary>
///     A page's delete refused inside the app's own transaction, over SQLite in memory: the page read its rows again
///     beside the transaction, which waited for the rows it had locked — on the very thread that was to roll it back.
/// </summary>
/// <remarks>What the page shows and says, over every database, is <c>ShownVersionParityTests</c>'.</remarks>
public sealed class RefusedInTransactionTests : IDisposable
{
    // Far past what a press takes; the command that waited gave up after thirty seconds and was tried again.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_delete_refused_after_another_row_was_written_ends_and_rolls_both_back()
    {
        using var toasts = Toast.Fake();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        await using var database = await StartDatabaseAsync();
        var (first, other) = (Galleon.Built("Revenge", 12), Galleon.Built("Ranger", 20));
        await first.Save(cancellationToken: Token);
        await other.Save(cancellationToken: Token);
        var page = Rendered.Render(new FleetPage(first.Id, other.Id));
        page.Shows("Revenge 12");
        await Galleon.Arm(first.Id, 9, Token);

        await Task.Run(async () => await page.Click("Delete"), Token).WaitAsync(Patience, Token);

        page.Shows("Revenge 9");
        toasts.Shown(ShownWrites.Message).Once();
        Assert.Equal(9, (await database.Load<Galleon>(first.Id, Token))!.Guns);
        Assert.Equal(20, (await database.Load<Galleon>(other.Id, Token))!.Guns);
    }

    // The galleon's Delete is the quartermaster's (CrudModels).
    private static ClaimsPrincipal Quartermaster() =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, "Quartermaster")], "Test"));

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    private sealed class FleetPage(Guid first, Guid other) : Component
    {
        private static readonly QuerySite ReadsGalleons = new([typeof(Galleon)], null);

        private Query<List<Galleon?>> Fleet => Query(ReadsGalleons, async _ =>
        {
            List<Galleon?> read = [await Galleon.FindOrDefault(first), await Galleon.FindOrDefault(other)];
            return read;
        });

        protected override Component? Render() =>
            Div[
                (Fleet.Data ?? []).OfType<Galleon>().Select(galleon => P.Key(galleon.Id)[$"{galleon.Name} {galleon.Guns}"]),
                Button.OnClick(Delete)["Delete"]
            ];

        private Task Delete() =>
            Db.Transaction(
                async () =>
                {
                    await Galleon.Arm(other, 30);
                    await Galleon.Delete(first);
                },
                manyAggregates: "the fleet changes as one");
    }
}
