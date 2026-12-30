using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Rask.SQLite.Limitations.Tests;

public sealed class Price
{
    public int Id { get; set; }
    public decimal Amount { get; set; }
}

public sealed class PriceContext(string connectionString) : DbContext
{
    public DbSet<Price> Prices => Set<Price>();

    protected override void OnConfiguring(DbContextOptionsBuilder options) =>
        options.UseSqlite(connectionString);
}

// These tests PIN the SQLite limitations documented in https://rask.sh/docs/guides/sqlite/ — they demonstrate the real
// behavior (not Rask code), so the "when to outgrow SQLite" guidance stays honest and can't silently drift.
public sealed class SqliteLimitationsTests : IDisposable
{
    private readonly InMemorySqlite _database = new();

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_database.ConnectionString);
        connection.Open();
        return connection;
    }

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    private static void Exec(SqliteConnection connection, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    [Fact]
    public void Dynamic_typing_a_text_value_fits_an_integer_column()
    {
        using var db = Open();
        Exec(db, "CREATE TABLE n (x INTEGER);");

        Exec(db, "INSERT INTO n (x) VALUES ('lots');"); // not enforced — affinity can't coerce it

        Assert.Equal("lots", Scalar(db, "SELECT x FROM n"));
        Assert.Equal("text", Scalar(db, "SELECT typeof(x) FROM n")); // stored as TEXT, no error
    }

    [Fact]
    public void No_native_decimal_real_arithmetic_is_inexact()
    {
        using var db = Open();

        // REAL money loses precision — the classic 0.1 + 0.2 != 0.3. (This is why EF Core avoids REAL.)
        Assert.Equal(0L, Scalar(db, "SELECT (0.1 + 0.2 = 0.3)")); // false
        Assert.NotEqual(0.3, Convert.ToDouble(Scalar(db, "SELECT 0.1 + 0.2")));
    }

    [Fact]
    public void EF_Core_stores_decimal_as_text_to_keep_precision()
    {
        using (var ctx = new PriceContext(_database.ConnectionString))
        {
            ctx.Database.EnsureCreated();
            ctx.Prices.Add(new Price { Amount = 19.95m });
            ctx.SaveChanges();
        }

        // EF Core stores decimal as TEXT (not REAL), so the value round-trips exactly...
        using var read = new PriceContext(_database.ConnectionString);
        Assert.Equal(19.95m, read.Prices.Single().Amount);

        // ...and the raw column really is TEXT. Arithmetic, comparisons and Sum/Average/Min/Max still
        // translate — EF Core registers managed ef_add/ef_compare/ef_sum/… helpers for them — and an
        // ORDER BY is emitted as `COLLATE EF_DECIMAL` so the text sorts numerically. What that rests on
        // is pinned by Decimal_ordering_depends_on_an_EF_registered_collation below.
        using var raw = Open();
        Assert.Equal("text", Scalar(raw, "SELECT typeof(Amount) FROM Prices"));
    }

    [Fact]
    public void Decimal_ordering_depends_on_an_EF_registered_collation()
    {
        using var ctx = new PriceContext(_database.ConnectionString);

        // Sorting TEXT numerically needs a collation, so EF Core emits one rather than a bare ORDER BY.
        var sql = ctx.Prices.OrderBy(p => p.Amount).ToQueryString();

        Assert.Contains("COLLATE \"EF_DECIMAL\"", sql, StringComparison.Ordinal);  // quoted since EF Core 11

        // EF registers EF_DECIMAL as decimal.Compare(decimal.Parse(x), decimal.Parse(y)) — with no
        // IFormatProvider. The stored text is invariant, so on a locale where '.' is the GROUP separator
        // the comparison reads a different number than the one stored, and where '.' is neither
        // separator it throws inside a native callback that cannot be unwound, taking the process with
        // it. Rask replaces the collation with an invariant, total one (see SqliteCollations); this
        // asserts the upstream mechanism directly rather than through SQLite, which would abort the host.
        //
        // Both formats are spelled out rather than looked up by culture name: what a named culture uses
        // as its separators is ICU data, and it differs between macOS and Linux.
        var dotGroups = new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };
        var dotIsNeither = new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = " " };

        Assert.Equal(1995m, decimal.Parse("19.95", dotGroups));
        Assert.Throws<FormatException>(() => decimal.Parse("19.95", dotIsNeither));
    }

    [Fact]
    public void DateTime_and_Guid_are_stored_as_text()
    {
        using var db = Open();
        Exec(db, "CREATE TABLE e (d, g);");

        using (var insert = db.CreateCommand())
        {
            insert.CommandText = "INSERT INTO e (d, g) VALUES ($d, $g)";
            insert.Parameters.AddWithValue("$d", DateTime.UtcNow);
            insert.Parameters.AddWithValue("$g", Guid.NewGuid());
            insert.ExecuteNonQuery();
        }

        Assert.Equal("text", Scalar(db, "SELECT typeof(d) FROM e"));
        Assert.Equal("text", Scalar(db, "SELECT typeof(g) FROM e"));
    }

    public void Dispose() => _database.Dispose();
}
