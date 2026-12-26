using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Rask.Providers.E2E.Tests;

public sealed class Speaker
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string Code { get; set; } = "";
}

/// <summary>A handle no two speakers share, whatever its case.</summary>
public sealed class Handle
{
    public int Id { get; set; }

    public string Text { get; set; } = "";
}

/// <summary>A badge keyed by its text.</summary>
public sealed class Badge
{
    public string Id { get; set; } = "";

    public string Label { get; set; } = "";
}

/// <summary>
///     A model with nothing in it about how text compares: the app's language decides, on every database. On SQL Server
///     the database is one made before, under the server's own default collation — as TA's and Eszaf's are.
/// </summary>
public sealed class TextOrderDbContext(DbContextOptions<TextOrderDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_text_order";

    public DbSet<Speaker> Speakers => Set<Speaker>();

    public DbSet<Handle> Handles => Set<Handle>();

    public DbSet<Badge> Badges => Set<Badge>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (Database.IsNpgsql())
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        modelBuilder.Entity<Speaker>().HasIndex(s => s.Code).IsUnique();
        modelBuilder.Entity<Handle>().HasIndex(h => h.Text).IsUnique();
    }
}

/// <summary>The English app's model.</summary>
public sealed class EnglishTextOrderDbContext(DbContextOptions<EnglishTextOrderDbContext> options) : DbContext(options)
{
    public DbSet<Speaker> Speakers => Set<Speaker>();
}

/// <summary>
///     A Hungarian app on each provider, written once: a bare <c>OrderBy</c> is the Hungarian alphabet everywhere — and in
///     memory — and text compares case aside, accents kept apart, with nothing in the model saying so.
/// </summary>
public abstract class TextOrderParityTests : IAsyncLifetime
{
    /// <summary>The Hungarian alphabet: digraphs, a doubled one, accents after their letters, case aside.</summary>
    internal static readonly string[] Alphabet =
    [
        "Ábel", "Ádám", "Cukor", "Csaba", "Cserép", "Dzurák", "Dzsungel", "Egér", "Éva", "Gyula", "Gyümölcs", "kasza",
        "kassza", "Kovacs", "kovács", "Kovács", "Lyuk", "megy", "meggy", "Nagy", "Nyúl", "Olga", "Ödön", "Őz", "Szabó",
        "Szőke", "Tyúk", "Zoltán", "Zsolt",
    ];

    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected abstract bool Available { get; }

    private protected abstract string SkipReason { get; }

    /// <summary>
    ///     Whether a text key compares byte for byte. SQL Server's keys compare by the database's default collation until
    ///     the move to PostgreSQL: a key column made otherwise than its foreign keys refuses the key (error 1757).
    /// </summary>
    private protected virtual bool KeysAreBinary => true;

    /// <summary>
    ///     Whether a hyphen counts at the first level, so <c>Kis-Nagy</c> comes before <c>Kisnagy</c>, as ICU orders it;
    ///     SQL Server's Windows collations sort by word, the hyphen counting only after the letters.
    /// </summary>
    private protected virtual bool HyphenOrdersFirst => true;

    private protected abstract DbContext NewContext();

    private protected abstract Task Recreate(DbContext db);

    private protected abstract Task Drop(DbContext db);

    public async ValueTask InitializeAsync()
    {
        if (!Available)
        {
            return;
        }

        await using var db = NewContext();
        await Recreate(db);
        db.AddRange(Alphabet.Select((name, i) => Named(name, Code(name, i))));
        db.AddRange(Named("Árvíztűrő Tükörfúrógép", "a-1"), Named("Kis-Nagy", "h-1"), Named("Kisnagy", "h-2"));
        await db.SaveChangesAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (Available)
        {
            await using var db = NewContext();
            await Drop(db);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task A_bare_order_by_is_the_Hungarian_alphabet_as_a_bare_order_by_in_memory_is()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();

        var ordered = await Seeded(db).OrderBy(s => s.Name).ThenBy(s => s.Code).Select(s => s.Name).ToListAsync(Ct);
        var memory = TextOrderParityTestsAccess.InMemory("hu", Alphabet);

        Assert.Equal(Alphabet, ordered);
        Assert.Equal(Alphabet, memory);
    }

    [Fact]
    public async Task A_descending_order_is_the_ascending_one_reversed()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();

        var ordered = await Seeded(db).OrderByDescending(s => s.Name).ThenByDescending(s => s.Code).Select(s => s.Name).ToListAsync(Ct);

        Assert.Equal(Alphabet.Reverse(), ordered);
    }

    [Fact]
    public async Task A_hyphenated_name_orders_beside_the_one_written_together()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();

        var ordered = await Speakers(db).OrderBy(s => s.Name).Select(s => s.Name).ToListAsync(Ct);
        var hyphenated = ordered.IndexOf("Kis-Nagy");
        var together = ordered.IndexOf("Kisnagy");

        Assert.Equal(1, Math.Abs(hyphenated - together));
        Assert.Equal(HyphenOrdersFirst, hyphenated < together);
        Assert.True(TextOrderParityTestsAccess.InMemory("hu", ["Kisnagy", "Kis-Nagy"]) is ["Kis-Nagy", "Kisnagy"]);
    }

    [Fact]
    public async Task A_search_ignores_case_and_keeps_accents_apart()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();
        var typed = "kovács";
        var start = "kov";
        var shouted = "KOVÁCS";
        var unaccented = "kovacs";

        var contains = await Codes(Speakers(db).Where(s => s.Name.Contains(typed)));
        var starts = await Codes(Speakers(db).Where(s => s.Name.StartsWith(start)));
        var equal = await Codes(Speakers(db).Where(s => s.Name == shouted));
        var accentsApart = await Codes(Speakers(db).Where(s => s.Name.Contains(unaccented)));

        Assert.Equal(["n15", "n16"], contains);
        Assert.Equal(["n14", "n15", "n16"], starts);
        Assert.Equal(["n15", "n16"], equal);
        Assert.Equal(["n14"], accentsApart);
    }

    [Fact]
    public async Task A_unique_index_refuses_the_same_text_in_another_case()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();
        db.Add(new Handle { Text = "Kovács" });
        await db.SaveChangesAsync(Ct);

        db.Add(new Handle { Text = "KOVÁCS" });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_unique_index_takes_the_same_letters_with_other_accents()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();

        db.AddRange(new Handle { Text = "Kovacs" }, new Handle { Text = "Kovács" });
        await db.SaveChangesAsync(Ct);

        Assert.Equal(2, await db.Set<Handle>().CountAsync(Ct));
    }

    [Fact]
    public async Task A_text_key_in_another_case_is_another_key_where_keys_are_binary()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();
        db.Add(new Badge { Id = "kovács", Label = "a" });
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();

        db.Add(new Badge { Id = "KOVÁCS", Label = "b" });
        var saved = await Saved(db);
        var found = await db.Set<Badge>().CountAsync(b => b.Id == "kovács", Ct);

        Assert.Equal(KeysAreBinary, saved);
        Assert.Equal(1, found);
    }

    private protected static IQueryable<Speaker> Speakers(DbContext db) => db.Set<Speaker>();

    private protected static Speaker Named(string name, string code) => new() { Name = name, Code = code };

    // The alphabet's rows alone: not the long name, nor the hyphenated pair.
    private static IQueryable<Speaker> Seeded(DbContext db) => Speakers(db).Where(s => s.Code != "a-1" && !s.Code.StartsWith("h"));

    // n01… in the alphabet's own order, so a tie the database leaves (Kovács and kovács) is broken as memory breaks it.
    private static string Code(string name, int at) =>
        string.Equals(name, "Csaba", StringComparison.Ordinal) ? "c-1" : string.Create(CultureInfo.InvariantCulture, $"n{at + 1:00}");

    private static Task<List<string>> Codes(IQueryable<Speaker> speakers) =>
        speakers.Select(s => s.Code).OrderBy(c => c).ToListAsync(Ct);

    private static async Task<bool> Saved(DbContext db)
    {
        try
        {
            await db.SaveChangesAsync(Ct);
            return true;
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}

/// <summary>What every provider holds to beyond the order: case aside beyond ASCII, a search's wildcards as written.</summary>
public abstract class CaseInsensitiveTextOrderParityTests : TextOrderParityTests
{
    /// <summary>
    ///     Whether <c>Replace</c> matches the value case aside: SQL Server's <c>REPLACE</c> does, by the collation;
    ///     SQLite's <c>replace</c> and PostgreSQL's (which refuses a nondeterministic collation) replace the exact value.
    /// </summary>
    private protected virtual bool ReplaceIgnoresCase => false;

    [Fact]
    public async Task Equality_ignores_case_beyond_ASCII_and_keeps_accents_apart()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();

        var found = await Speakers(db).Where(s => s.Name == "ÁRVÍZTŰRŐ TÜKÖRFÚRÓGÉP").Select(s => s.Code).ToListAsync(Ct);
        var unaccented = await Speakers(db).CountAsync(s => s.Name == "Arvizturo Tukorfurogep", Ct);

        Assert.Equal(["a-1"], found);
        Assert.Equal(0, unaccented);
    }

    [Fact]
    public async Task Searching_inside_the_text_ignores_case_beyond_ASCII()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();
        var end = "FÚRÓGÉP";

        var contains = await Speakers(db).Where(s => s.Name.Contains("árv")).Select(s => s.Code).ToListAsync(Ct);
        var starts = await Speakers(db).Where(s => s.Name.StartsWith("ÁRVÍZ")).Select(s => s.Code).ToListAsync(Ct);
        var ends = await Speakers(db).Where(s => s.Name.EndsWith(end)).Select(s => s.Code).ToListAsync(Ct);

        Assert.Equal(["a-1"], contains);
        Assert.Equal(["a-1"], starts);
        Assert.Equal(["a-1"], ends);
    }

    [Fact]
    public async Task A_percent_or_an_underscore_in_the_search_matches_only_itself()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = await WithAsync(Named("50% off_now", "p-1"), Named("500 offXnow", "p-2"));
        var percent = "0% OFF_";
        var underscore = "_";

        var found = await Speakers(db).Where(s => s.Name.Contains(percent)).Select(s => s.Code).ToListAsync(Ct);
        var underscored = await Speakers(db).Where(s => s.Name.Contains(underscore)).Select(s => s.Code).ToListAsync(Ct);

        Assert.Equal(["p-1"], found);
        Assert.Equal(["p-1"], underscored);
    }

    [Fact]
    public async Task Searching_by_another_column_ignores_case_and_takes_its_percent_literally()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = await WithAsync(
            Named("Nagy X-9 Elek", "x-9"),
            Named("Abxdz", "b%d"),
            Named("Ab%Ez", "B%E"),
            Named("X-7 Kiss", "x-7"),
            Named("Kiss x-8", "X-8"));

        var contains = await Speakers(db).Where(s => s.Name.Contains(s.Code)).Select(s => s.Code).ToListAsync(Ct);
        var starts = await Speakers(db).Where(s => s.Name.StartsWith(s.Code)).Select(s => s.Code).ToListAsync(Ct);
        var ends = await Speakers(db).Where(s => s.Name.EndsWith(s.Code)).Select(s => s.Code).ToListAsync(Ct);

        Assert.Equal(["B%E", "X-8", "x-7", "x-9"], contains.Order(StringComparer.Ordinal));
        Assert.Equal(["x-7"], starts);
        Assert.Equal(["X-8"], ends);
    }

    [Fact]
    public async Task IndexOf_ignores_case_and_keeps_accents_apart()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();
        var typed = "TŰRŐ";
        var unaccented = "turo";

        var at = await Speakers(db).Where(s => s.Code == "a-1").Select(s => s.Name.IndexOf(typed)).SingleAsync(Ct);
        var missing = await Speakers(db).Where(s => s.Code == "a-1").Select(s => s.Name.IndexOf(unaccented)).SingleAsync(Ct);

        Assert.Equal(5, at);
        Assert.Equal(-1, missing);
    }

    [Fact]
    public async Task Replace_replaces_the_value_in_the_case_the_provider_matches_it()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();
        var exact = "tűrő";
        var upper = "TŰRŐ";

        var replaced = await Speakers(db).Where(s => s.Code == "a-1").Select(s => s.Name.Replace(exact, "-")).SingleAsync(Ct);
        var otherCase = await Speakers(db).Where(s => s.Code == "a-1").Select(s => s.Name.Replace(upper, "-")).SingleAsync(Ct);

        Assert.Equal("Árvíz- Tükörfúrógép", replaced);
        Assert.Equal(ReplaceIgnoresCase ? "Árvíz- Tükörfúrógép" : "Árvíztűrő Tükörfúrógép", otherCase);
    }

    [Fact]
    public async Task A_unique_index_refuses_a_code_in_another_case()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();

        db.Add(Named("Csaba Again", "C-1"));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    /// <summary>A context on the seeded table with <paramref name="speakers" /> added beside the seed.</summary>
    private protected async Task<DbContext> WithAsync(params Speaker[] speakers)
    {
        var db = NewContext();
        db.AddRange(speakers);
        await db.SaveChangesAsync(Ct);
        return db;
    }
}

/// <summary>
///     SQL Server, on a database made before under the server's default collation (<c>SQL_Latin1_General_CP1_CI_AS</c>)
///     and never migrated: every text <c>ORDER BY</c> is written in Hungarian; equality and <c>LIKE</c> compare by the
///     database's own case-insensitive collation.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SqlServerTextOrderTests : CaseInsensitiveTextOrderParityTests
{
    private const string DatabaseName = "rask_e2e_text_order";

    private const string NewDatabaseName = "rask_e2e_text_order_new";

    private protected override bool Available => SqlServer.Available;

    private protected override bool ReplaceIgnoresCase => true;

    private protected override bool KeysAreBinary => false;

    private protected override bool HyphenOrdersFirst => false;

    private protected override string SkipReason => SqlServer.SkipReason;

    private protected override DbContext NewContext() =>
        new TextOrderDbContext(new DbContextOptionsBuilder<TextOrderDbContext>().UseRaskSqlServerAt(SqlServer.Database(DatabaseName)).Options);

    // A database another tool made, in the server's default collation: EnsureCreated adds the tables and alters nothing.
    private protected override async Task Recreate(DbContext db)
    {
        await SqlServer.RecreateDatabaseAsync(DatabaseName);
        await db.Database.EnsureCreatedAsync(Ct);
    }

    private protected override Task Drop(DbContext db) => SqlServer.DropDatabaseAsync(DatabaseName);

    [Fact]
    public async Task The_database_keeps_its_own_collation_and_the_order_by_says_Hungarian()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();

        var collation = await Collation(DatabaseName);
        var sql = db.Set<Speaker>().OrderBy(s => s.Name).ToQueryString();

        Assert.DoesNotContain("Hungarian", collation, StringComparison.Ordinal);
        Assert.Contains("COLLATE Hungarian_100_CI_AS_SC", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_database_Rask_creates_is_created_in_the_app_s_language()
    {
        Assert.SkipUnless(Available, SkipReason);
        await SqlServer.DropDatabaseAsync(NewDatabaseName);
        await using var db = new TextOrderDbContext(new DbContextOptionsBuilder<TextOrderDbContext>()
            .UseRaskSqlServerAt(SqlServer.Database(NewDatabaseName)).Options);

        await db.Database.EnsureCreatedAsync(Ct);
        var collation = await Collation(NewDatabaseName);
        await SqlServer.DropDatabaseAsync(NewDatabaseName);

        Assert.Equal("Hungarian_100_CI_AS_SC", collation);
    }

    private static async Task<string> Collation(string database)
    {
        await using var connection = new SqlConnection(SqlServer.Database(database));
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand("SELECT CONVERT(nvarchar(128), DATABASEPROPERTYEX(DB_NAME(), 'Collation'))", connection);
        return (string)(await command.ExecuteScalarAsync(Ct))!;
    }
}

public sealed class SqliteTextOrderTests : CaseInsensitiveTextOrderParityTests
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"rask-e2e-text-order-{Guid.NewGuid():N}.db");

    private protected override bool Available => true;

    private protected override string SkipReason => "";

    private protected override DbContext NewContext() =>
        new TextOrderDbContext(new DbContextOptionsBuilder<TextOrderDbContext>().UseRaskSqliteAt($"Data Source={_path}").Options);

    private protected override Task Recreate(DbContext db) => db.Database.EnsureCreatedAsync(Ct);

    private protected override Task Drop(DbContext db)
    {
        SqliteConnection.ClearPool((SqliteConnection)db.Database.GetDbConnection());
        File.Delete(_path);
        return Task.CompletedTask;
    }
}

/// <summary>
///     PostgreSQL through <c>UseRaskPostgres</c>: a nondeterministic ICU collation its migrations create (PostgreSQL 18+,
///     for <c>LIKE</c>), in a schema the search path finds first.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PostgresTextOrderTests : CaseInsensitiveTextOrderParityTests
{
    private protected override bool Available => Postgres.Available;

    private protected override string SkipReason => Postgres.SkipReason;

    private protected override DbContext NewContext() =>
        PostgresText.Context<TextOrderDbContext>(TextOrderDbContext.Schema, "hu", static o => new TextOrderDbContext(o));

    private protected override Task Recreate(DbContext db) => Postgres.ResetSchemaAsync(db, TextOrderDbContext.Schema);

    private protected override Task Drop(DbContext db) => Postgres.DropSchemaAsync(db, TextOrderDbContext.Schema);

    [Fact]
    public async Task A_regular_expression_and_ILike_run_on_the_nondeterministic_column()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();

        var regex = await Speakers(db).Where(s => Regex.IsMatch(s.Name, "^Árv")).Select(s => s.Code).ToListAsync(Ct);
        var ilike = await Speakers(db).Where(s => EF.Functions.ILike(s.Name, "árvíz%")).Select(s => s.Code).ToListAsync(Ct);

        Assert.Equal(["a-1"], regex);
        Assert.Equal(["a-1"], ilike);
    }

    [Fact]
    public async Task Replace_s_answer_compares_by_the_column_s_collation_again()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();
        var exact = "tűrő";

        var found = await Speakers(db).Where(s => s.Name.Replace(exact, "-") == "ÁRVÍZ- TÜKÖRFÚRÓGÉP").Select(s => s.Code).ToListAsync(Ct);

        Assert.Equal(["a-1"], found);
    }

}

/// <summary>
///     An app that names no language: English — case aside, accents after the letters. Here on SQLite alone: each language
///     is one more of EF Core's internal service providers per provider, of which a process may build twenty; SQL Server's
///     and PostgreSQL's English are read off their SQL in their own suites.
/// </summary>
public abstract class EnglishTextOrderParityTests : IAsyncLifetime
{
    private static readonly string[] English = ["Csaba", "Cukor", "Kovacs", "kovács", "Ödön", "Olga", "Zoltán"];

    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected abstract bool Available { get; }

    private protected abstract string SkipReason { get; }

    private protected abstract DbContext NewContext();

    private protected abstract Task Recreate(DbContext db);

    private protected abstract Task Drop(DbContext db);

    public async ValueTask InitializeAsync()
    {
        if (!Available)
        {
            return;
        }

        await using var db = NewContext();
        await Recreate(db);
        db.AddRange(English.Reverse().Select((name, i) => new Speaker { Name = name, Code = string.Create(CultureInfo.InvariantCulture, $"e{i}") }));
        await db.SaveChangesAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (Available)
        {
            await using var db = NewContext();
            await Drop(db);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task A_bare_order_by_is_English_order_as_in_memory()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();

        var ordered = await db.Set<Speaker>().OrderBy(s => s.Name).Select(s => s.Name).ToListAsync(Ct);
        var memory = TextOrderParityTestsAccess.InMemory("en", English);

        Assert.Equal(English, ordered);
        Assert.Equal(English, memory);
    }

    [Fact]
    public async Task Equality_ignores_case_and_keeps_accents_apart()
    {
        Assert.SkipUnless(Available, SkipReason);
        await using var db = NewContext();
        var shouted = "KOVÁCS";

        var found = await db.Set<Speaker>().Where(s => s.Name == shouted).Select(s => s.Name).ToListAsync(Ct);

        Assert.Equal(["kovács"], found);
    }
}

/// <summary>The in-memory order the parity tests compare with, for the English ones too.</summary>
internal static class TextOrderParityTestsAccess
{
    internal static string[] InMemory(string culture, IEnumerable<string> names)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            return [.. names.OrderBy(n => n)];
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}

public sealed class SqliteEnglishTextOrderTests : EnglishTextOrderParityTests
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"rask-e2e-text-order-en-{Guid.NewGuid():N}.db");

    private protected override bool Available => true;

    private protected override string SkipReason => "";

    private protected override DbContext NewContext() =>
        new EnglishTextOrderDbContext(new DbContextOptionsBuilder<EnglishTextOrderDbContext>()
            .UseRaskSqliteAt($"Data Source={_path}", culture: Culture.En).Options);

    private protected override Task Recreate(DbContext db) => db.Database.EnsureCreatedAsync(Ct);

    private protected override Task Drop(DbContext db)
    {
        SqliteConnection.ClearPool((SqliteConnection)db.Database.GetDbConnection());
        File.Delete(_path);
        return Task.CompletedTask;
    }
}

/// <summary>A PostgreSQL context in a schema of its own, which the search path finds first — its <c>rask_text</c> with it.</summary>
internal static class PostgresText
{
    internal static TContext Context<TContext>(string schema, string culture, Func<DbContextOptions<TContext>, TContext> create)
        where TContext : DbContext =>
        create(new DbContextOptionsBuilder<TContext>()
            .UseRaskPostgresAt(new NpgsqlConnectionStringBuilder(Postgres.Required) { SearchPath = schema }.ConnectionString, culture: culture)
            .Options);
}
