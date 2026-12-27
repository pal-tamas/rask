using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// A create writes what it is given and nothing else: a member the draft leaves out keeps its initializer, and the generated
// CreateRequest starts where the initializer does.
public sealed class DraftStartTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_member_a_draft_leaves_out_keeps_its_initializer()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Trimaran.Create(new TrimaranDraft("Triton", Insured: false));

        var stored = (await database.Load<Trimaran>(made.Id, Token))!;
        Assert.Equal(("Triton", "Onward", "blue", false), (stored.Name, stored.Motto, stored.Trim?.Value, stored.Insured));
    }

    [Fact]
    public async Task A_member_a_request_leaves_out_keeps_its_initializer()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Trimaran.Create(new Trimaran.CreateRequest { Name = "Triton" });

        var stored = (await database.Load<Trimaran>(made.Id, Token))!;
        Assert.Equal(("Triton", "Onward", "blue", true), (stored.Name, stored.Motto, stored.Trim?.Value, stored.Insured));
    }

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
