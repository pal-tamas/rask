using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data.Tests;

// A Guid-keyed entity, given its id where it is built (RASK239), saved the way a domain operation saves — through a
// context. A Guid key left empty is a state nothing can build any more, so no test asks for its refusal.
public sealed class Voucher : Aggregate<Guid>
{
    public global::Rask.Values.Timestamp CreatedAt { get; }
    public global::Rask.Values.Timestamp UpdatedAt { get; }

    private Voucher() { }

    public string Code { get; private set; } = "";

    public static Voucher Issue(string code) => new() { Code = code };

    public new void Delete() => base.Delete();
}

public sealed class ModelKeyConventionTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    [Fact]
    public async Task An_entity_that_assigns_its_own_key_is_inserted_with_it()
    {
        await using var database = await StartDatabaseAsync();
        var voucher = Voucher.Issue("OK");

        database.Context.Add(voucher);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(await database.Load<Voucher>(voucher.Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_key_nobody_configured_is_never_generated()
    {
        using var context = new PlainContext(Options<PlainContext>());

        Assert.Equal(ValueGenerated.Never, KeyOf(context).ValueGenerated);
    }

    [Fact]
    public void A_key_the_application_configured_as_generated_is_left_as_it_was()
    {
        // An app with a context of its own calls ApplyRaskConventions AFTER its configuration, so the
        // convention must not overwrite what it was told.
        using var context = new OwnKeyContext(Options<OwnKeyContext>());

        Assert.Equal(ValueGenerated.OnAdd, KeyOf(context).ValueGenerated);
    }

    private static DbContextOptions<TContext> Options<TContext>()
        where TContext : DbContext =>
        OptionsLayout.LikeAddDbContext<TContext>().UseSqlite("Data Source=:memory:").Options;

    private static IProperty KeyOf(DbContext context) =>
        context.Model.FindEntityType(typeof(Voucher))!.FindProperty(nameof(Voucher.Id))!;

    private sealed class PlainContext(DbContextOptions<PlainContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Voucher>();
            modelBuilder.ApplyRaskConventions();
        }
    }

    private sealed class OwnKeyContext(DbContextOptions<OwnKeyContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Voucher>().Property(v => v.Id).ValueGeneratedOnAdd();
            modelBuilder.ApplyRaskConventions();
        }
    }
}
