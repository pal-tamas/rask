using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// An entity that writes two of its writes itself. Written wins: a factory takes the generated Create's place, and a
// type's own Delete wins over the generated extension member of the same signature — while the Update it does not
// write is still the generated one.
public sealed partial class Ticket : Aggregate<Guid>
{
    public global::Rask.Values.Timestamp CreatedAt { get; }
    public global::Rask.Values.Timestamp UpdatedAt { get; }

    private Ticket() { }

    [Required]
    public string Title { get; private set; } = "";

    public bool Urgent { get; private set; }

    public void Update(UpdateRequest r) => base.Update(r);

    public static Task<Ticket> Create(string title, bool urgent) =>
        Create<Ticket>(() => new Ticket { Title = title.Trim().ToUpperInvariant(), Urgent = urgent });

    public static Task Delete(Guid id, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("A ticket is closed, never deleted.");

    public new void Delete() => base.Delete();
}

public sealed class GeneratedModelOverrideTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    [Fact]
    public async Task A_create_the_entity_writes_replaces_the_generated_one()
    {
        await using var database = await StartDatabaseAsync();

        var created = await Ticket.Create("  printer jam ", urgent: false, TestContext.Current.CancellationToken);

        Assert.Equal("PRINTER JAM", created.Title);
        Assert.Equal("PRINTER JAM", (await database.Load<Ticket>(created.Id, TestContext.Current.CancellationToken))!.Title);
    }

    [Fact]
    public async Task A_delete_the_entity_declares_is_the_one_every_call_site_reaches()
    {
        await using var database = await StartDatabaseAsync();
        var created = await Ticket.Create("fax", urgent: false, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Ticket.Delete(created.Id, TestContext.Current.CancellationToken));

        Assert.NotNull(await database.Load<Ticket>(created.Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_write_the_entity_does_not_declare_is_still_the_generated_one()
    {
        await using var database = await StartDatabaseAsync();
        var created = await Ticket.Create("scanner", urgent: false, TestContext.Current.CancellationToken);

        await Ticket.Update(created.Id, created.Version, created.Title, urgent: true, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True((await database.Load<Ticket>(created.Id, TestContext.Current.CancellationToken))!.Urgent);
    }
}
