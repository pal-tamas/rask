using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests.Package;

/// <summary>A delivery note of an existing app: numbered tenants, no framework columns.</summary>
public sealed class DeliveryNote : Aggregate<int>, IBelongsTo<GuidShop>
{
    private readonly List<DeliveryNoteTransaction> _packings = [];

    public int? TenantId { get; private set; }

    public string Number { get; private set; } = "";

    public IReadOnlyList<DeliveryNoteTransaction> Packings => _packings;

    public static DeliveryNote Issue(string number, IEnumerable<(int TransactionId, decimal Quantity)> rows)
    {
        var note = new DeliveryNote { Number = number };
        note.Fill(rows);
        return note;
    }

    /// <summary>What the old app did on every save of a note: its packings cleared and refilled from the form's list.</summary>
    public void Fill(IEnumerable<(int TransactionId, decimal Quantity)> rows)
    {
        _packings.Clear();
        _packings.AddRange(rows.Select(static r => DeliveryNoteTransaction.For(r.TransactionId, r.Quantity)));
    }

    public static void Configure(EntityTypeBuilder<DeliveryNote> builder) => builder.ToTable("DeliveryNotes");
}

/// <summary>A package transaction of the same app.</summary>
public sealed class Transaction : Aggregate<int>, IBelongsTo<GuidShop>
{
    public int? TenantId { get; private set; }

    public int ProductId { get; private set; }

    public static void Configure(EntityTypeBuilder<Transaction> builder) => builder.ToTable("Transactions");
}

/// <summary>Which transactions packed a note, keyed by the pair: no Id, no TenantId, no stamps.</summary>
public sealed partial class DeliveryNoteTransaction : Entity<(DeliveryNote, Transaction)>
{
    public decimal Quantity { get; private set; }

    internal static DeliveryNoteTransaction For(int transactionId, decimal quantity) =>
        new() { TransactionId = transactionId, Quantity = quantity };

    internal void Measure(decimal quantity) => Quantity = quantity;

    public static void Configure(EntityTypeBuilder<DeliveryNoteTransaction> builder)
    {
        builder.ToTable("DeliveryNoteTransactions");
        builder.Property(t => t.Quantity).HasPrecision(18, 9);
    }
}

/// <summary>The context the read tests open.</summary>
public sealed class PackageContext(DbContextOptions<PackageContext> options) : RaskDbContext(options);

/// <summary>A context of the app's own, wired by hand: it maps the tables and asks for Rask's conventions.</summary>
public sealed class HandWiredPackageContext(DbContextOptions<HandWiredPackageContext> options) : DbContext(options), ITenantScoped
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DeliveryNote>().ToTable("DeliveryNotes");
        modelBuilder.Entity<Transaction>().ToTable("Transactions");
        modelBuilder.Entity<DeliveryNoteTransaction>().ToTable("DeliveryNoteTransactions");
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
/// An entity keyed by several columns, declared as a tuple of types, read over a table an existing app made: the key
/// parts, a filter on one of them, the navigation to the other aggregate, the tenant through the note, and the
/// <c>Include</c> from the note.
/// </summary>
public sealed class CompositeKeyReadTests : IAsyncLifetime
{
    private const int Acme = 7;
    private const int Globex = 8;

    private readonly InMemorySqlite _sqlite = new();
    private ServiceProvider _app;

    // The model surface pointed at this class's app for the test's flow alone (Db.Use): a constructor runs in the flow
    // its test does, which InitializeAsync, being async, does not hand on.
    private readonly IDisposable _db;

    public CompositeKeyReadTests()
    {
        var connection = _sqlite.ConnectionString;
        var services = new ServiceCollection();
        services.AddRaskEvents();
        services.AddRaskData<PackageContext>();
        services.AddDbContextFactory<PackageContext>((sp, o) => o
            .UseSqlite(connection)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
        services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(connection));

        _app = services.BuildServiceProvider(validateScopes: true);
        _db = Db.Use(_app);
    }

    public async ValueTask InitializeAsync()
    {
        await using var context = await OpenAsync();
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE "DeliveryNotes" ("id" INTEGER NOT NULL PRIMARY KEY, "number" TEXT NOT NULL, "tenant_id" INTEGER NULL, "version" INTEGER NOT NULL DEFAULT 1);
            CREATE TABLE "Transactions" ("id" INTEGER NOT NULL PRIMARY KEY, "product_id" INTEGER NOT NULL, "tenant_id" INTEGER NULL, "version" INTEGER NOT NULL DEFAULT 1);
            CREATE TABLE "DeliveryNoteTransactions" (
                "delivery_note_id" INTEGER NOT NULL REFERENCES "DeliveryNotes" ("id"),
                "transaction_id" INTEGER NOT NULL REFERENCES "Transactions" ("id"),
                "quantity" TEXT NOT NULL,
                PRIMARY KEY ("delivery_note_id", "transaction_id"));
            INSERT INTO "DeliveryNotes" ("id", "number", "tenant_id") VALUES (1, 'A-1', 7), (2, 'A-2', 7), (3, 'G-1', 8);
            INSERT INTO "Transactions" ("id", "product_id", "tenant_id") VALUES (10, 100, 7), (11, 101, 7), (12, 102, 8);
            INSERT INTO "DeliveryNoteTransactions" VALUES (1, 10, '12.5'), (1, 11, '3.25'), (2, 11, '1'), (3, 12, '40');
            """,
            TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _db.Dispose();
        await _app.DisposeAsync();
        _sqlite.Dispose();
    }

    [Fact]
    public async Task The_table_is_keyed_by_its_parts_in_the_order_the_tuple_names_them()
    {
        await using var context = await OpenAsync();

        var key = context.Model.FindEntityType(typeof(DeliveryNoteTransaction))!.FindPrimaryKey()!;

        Assert.Equal(["DeliveryNoteId", "TransactionId"], key.Properties.Select(static p => p.Name));
        Assert.All(key.Properties, static p => Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, p.ValueGenerated));
    }

    [Fact]
    public void A_context_wired_by_hand_keys_the_table_by_the_same_parts()
    {
        using var context = new HandWiredPackageContext(OptionsLayout.LikeAddDbContext<HandWiredPackageContext>()
            .UseSqlite(_sqlite.ConnectionString).Options);

        var entity = context.Model.FindEntityType(typeof(DeliveryNoteTransaction))!;

        Assert.Equal(["DeliveryNoteId", "TransactionId"], entity.FindPrimaryKey()!.Properties.Select(static p => p.Name));
        Assert.Null(entity.FindProperty("Id"));
    }

    [Fact]
    public async Task The_read_face_reads_each_row_with_its_key_parts_and_the_transactions_product()
    {
        int[] noteIds = [1, 2];

        List<(int, int, decimal, int)> rows;
        using (TenantInFlight.Use(Acme))
        {
            rows = [.. (await DeliveryNoteTransaction.Where(t => noteIds.Contains(t.DeliveryNoteId))
                    .Select(t => new { t.DeliveryNoteId, t.TransactionId, t.Quantity, t.Transaction.ProductId }))
                .OrderBy(static r => r.DeliveryNoteId).ThenBy(static r => r.TransactionId)
                .Select(static r => (r.DeliveryNoteId, r.TransactionId, r.Quantity, r.ProductId))];
        }

        Assert.Equal([(1, 10, 12.5m, 100), (1, 11, 3.25m, 101), (2, 11, 1m, 101)], rows);
    }

    [Fact]
    public async Task A_filter_on_one_key_part_reads_only_the_rows_holding_that_value()
    {
        List<int> notes;
        using (TenantInFlight.Use(Acme))
        {
            notes = await DeliveryNoteTransaction.Where(t => t.TransactionId == 11).OrderBy(t => t.DeliveryNoteId)
                .Select(t => t.DeliveryNoteId);
        }

        Assert.Equal([1, 2], notes);
    }

    [Fact]
    public async Task The_navigation_back_to_the_note_reads_its_number()
    {
        List<string> numbers;
        using (TenantInFlight.Use(Acme))
        {
            numbers = await DeliveryNoteTransaction.Where(t => t.TransactionId == 10).Select(t => t.DeliveryNote.Number);
        }

        Assert.Equal(["A-1"], numbers);
    }

    [Fact]
    public async Task Rows_under_another_tenants_note_are_not_seen()
    {
        int count;
        int theirs;
        using (TenantInFlight.Use(Acme))
        {
            count = await DeliveryNoteTransaction.Count(TestContext.Current.CancellationToken);
            theirs = await DeliveryNoteTransaction.Count(t => t.DeliveryNoteId == 3, TestContext.Current.CancellationToken);
        }

        Assert.Equal(3, count);
        Assert.Equal(0, theirs);
    }

    [Fact]
    public async Task Including_the_packings_from_the_note_loads_them_with_their_key_parts()
    {
        DeliveryNoteRead? note;
        using (TenantInFlight.Use(Acme))
        {
            note = await DeliveryNote.Include(n => n.Packings).First(n => n.Id == 1, TestContext.Current.CancellationToken);
        }

        Assert.NotNull(note);
        Assert.Equal([10, 11], note.Packings.Select(static f => f.TransactionId).Order());
        Assert.All(note.Packings, static f => Assert.Equal(1, f.DeliveryNoteId));
    }

    private Task<PackageContext> OpenAsync() =>
        _app.GetRequiredService<IDbContextFactory<PackageContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
}
