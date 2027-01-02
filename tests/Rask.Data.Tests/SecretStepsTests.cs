using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

public sealed partial record StrongroomKey(string Value) : Secret;

/// <summary>A hashed value of the test's own, as Rask.Auth's SecretToken takes part in <c>Secrets.Hash</c>.</summary>
public sealed record StrongroomToken(string Hash) : IStoredHash
{
    public static StrongroomToken Of(string plain) => new(HashOf<StrongroomToken>(plain));

    static string IStoredHash.HashOf(string plain) => "h:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(plain)));

    static bool IStoredHash.IsStoredHash(string stored) => stored.StartsWith("h:", StringComparison.Ordinal);

    // Reaches the explicit static member, as Secrets.Hash does.
    private static string HashOf<T>(string plain)
        where T : IStoredHash => T.HashOf(plain);
}

public sealed class Strongroom : Aggregate<Guid>
{
    private Strongroom() { }

    public string Name { get; private set; } = "";

    public StrongroomKey? Key { get; private set; }

    public StrongroomToken? Token { get; private set; }

    public StrongroomToken? Spare => null;

    public static Strongroom Called(string name, string? key, string? token) =>
        new() { Name = name, Key = key is null ? null : StrongroomKey.Create(key), Token = token is null ? null : StrongroomToken.Of(token) };

    public static void Configure(EntityTypeBuilder<Strongroom> b)
    {
        b.Property(v => v.Token).HasConversion(t => t!.Hash, s => new StrongroomToken(s));
        b.Ignore(v => v.Spare);
    }
}

/// <summary>
///     The data steps over a secret column — <c>Secrets.Encrypt</c>, <c>Secrets.Reencrypt</c> and <c>Secrets.Hash</c> — move
///     each row in the column itself, leave a row already right, write nothing when a row refuses, and refuse what is no
///     column of the entity's own table.
/// </summary>
public sealed class SecretStepsTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly RingSecrets _ring = new();

    // The test's own key ring, for its flow alone: the constructor runs in the flow the test does.
    public SecretStepsTests() => SecretKeeping.UseInFlow(_ring);

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Encrypting_a_column_of_plain_text_writes_each_plain_row_once_and_leaves_a_null()
    {
        await using var database = await StartDatabaseAsync();
        database.Context.AddRange(Strongroom.Called("one", "ignored", null), Strongroom.Called("two", "k-two", null), Strongroom.Called("none", null, null));
        await database.Context.SaveChangesAsync(Cancel);
        await Overwrite("one", "Key", "pk_plain");
        var kept = await Column("two", "Key");

        var first = await Secrets.Encrypt((Strongroom v) => v.Key, Cancel);
        var second = await Secrets.Encrypt((Strongroom v) => v.Key, Cancel);
        await using var fresh = Fresh();
        var loaded = await fresh.Set<Strongroom>().OrderBy(v => v.Name).ToListAsync(Cancel);

        Assert.Equal((1, 0), (first, second));
        Assert.StartsWith("enc:1:", await Column("one", "Key"), StringComparison.Ordinal);
        Assert.Equal(kept, await Column("two", "Key"));
        Assert.Equal(new string?[] { null, "pk_plain", "k-two" }, loaded.Select(static v => v.Key?.Reveal()));
    }

    [Fact]
    public async Task Reencrypting_moves_every_secret_onto_the_current_key()
    {
        await using var database = await StartDatabaseAsync();
        database.Context.AddRange(Strongroom.Called("one", "k-one", null), Strongroom.Called("two", "k-two", null), Strongroom.Called("none", null, null));
        await database.Context.SaveChangesAsync(Cancel);

        _ring.Current = 2;
        var moved = await Secrets.Reencrypt((Strongroom v) => v.Key, Cancel);
        _ring.Revoked = 1;
        await using var fresh = Fresh();
        var loaded = await fresh.Set<Strongroom>().Where(v => v.Name != "none").OrderBy(v => v.Name).ToListAsync(Cancel);

        Assert.Equal(2, moved);
        Assert.StartsWith("enc:2:", await Column("one", "Key"), StringComparison.Ordinal);
        Assert.Equal(new[] { "k-one", "k-two" }, loaded.Select(static v => v.Key!.Reveal()));
    }

    [Fact]
    public async Task Reencrypting_a_column_with_a_row_that_does_not_open_refuses_and_writes_nothing()
    {
        await using var database = await StartDatabaseAsync();
        database.Context.AddRange(Strongroom.Called("one", "k-one", null), Strongroom.Called("two", "k-two", null));
        await database.Context.SaveChangesAsync(Cancel);
        await Overwrite("two", "Key", "pk_plain");
        var before = await Column("one", "Key");

        _ring.Current = 2;
        var refused = await Record.ExceptionAsync(() => Secrets.Reencrypt((Strongroom v) => v.Key, Cancel));

        Assert.IsAssignableFrom<CryptographicException>(refused);
        Assert.Equal(before, await Column("one", "Key"));
        Assert.Equal("pk_plain", await Column("two", "Key"));
    }

    [Fact]
    public async Task Hashing_a_column_of_plain_tokens_writes_each_plain_row_once_and_leaves_a_hash_and_a_null()
    {
        await using var database = await StartDatabaseAsync();
        database.Context.AddRange(Strongroom.Called("one", null, "ignored"), Strongroom.Called("two", null, "tok-two"), Strongroom.Called("none", null, null));
        await database.Context.SaveChangesAsync(Cancel);
        await Overwrite("one", "Token", "tok_plain   ");
        var kept = await Column("two", "Token");

        var first = await Secrets.Hash((Strongroom v) => v.Token, Cancel);
        var second = await Secrets.Hash((Strongroom v) => v.Token, Cancel);

        Assert.Equal((1, 0), (first, second));
        Assert.Equal(StrongroomToken.Of("tok_plain").Hash, await Column("one", "Token"));
        Assert.Equal(kept, await Column("two", "Token"));
        Assert.Null(await Column("none", "Token"));
    }

    [Fact]
    public async Task A_step_given_anything_but_a_column_of_an_entity_in_the_model_is_refused()
    {
        await using var database = await StartDatabaseAsync();
        database.Context.Add(Strongroom.Called("one", "k-one", null));
        await database.Context.SaveChangesAsync(Cancel);

        var made = await Record.ExceptionAsync(() => Secrets.Encrypt((Strongroom v) => StrongroomKey.Create("made"), Cancel));
        var unmapped = await Record.ExceptionAsync(() => Secrets.Reencrypt((Unmapped u) => u.Key, Cancel));
        var notColumn = await Record.ExceptionAsync(() => Secrets.Hash((Strongroom v) => v.Spare, Cancel));
        var noExpression = await Record.ExceptionAsync(() => Secrets.Encrypt<Strongroom, StrongroomKey>(null!, Cancel));

        Assert.Contains("(Partner p) => p.ApiKey", Assert.IsType<ArgumentException>(made).Message, StringComparison.Ordinal);
        Assert.Contains("is no entity of the model", Assert.IsType<ArgumentException>(unmapped).Message, StringComparison.Ordinal);
        Assert.Contains("is no column of its own table", Assert.IsType<ArgumentException>(notColumn).Message, StringComparison.Ordinal);
        Assert.IsType<ArgumentNullException>(noExpression);
    }

    [Fact]
    public async Task A_step_with_no_key_ring_registered_says_how_to_register_one()
    {
        SecretKeeping.UseInFlow(null);
        var before = SecretKeeping.Default;
        SecretKeeping.Default = null;

        var refused = await Record.ExceptionAsync(() => Secrets.Encrypt((Strongroom v) => v.Key, Cancel));
        SecretKeeping.Default = before;

        Assert.Contains("SecretKeeping.Default", Assert.IsType<InvalidOperationException>(refused).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_password_written_with_no_hasher_registered_says_how_to_register_one()
    {
        PasswordKeeping.UseInFlow(null);
        var before = PasswordKeeping.Default;
        PasswordKeeping.Default = null;

        var refused = Record.Exception(() => PasswordKeeping.Current);
        PasswordKeeping.Default = before;

        Assert.Contains("PasswordKeeping.Default", Assert.IsType<InvalidOperationException>(refused).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_one_text_value_with_no_constructor_taking_its_text_is_refused_naming_the_declaration()
    {
        var shape = typeof(Unmapped);

        var refused = Record.Exception(static () => OneTextValue.Maker<Unmapped>());

        Assert.Contains("record " + shape.Name + "(string Value)", Assert.IsType<InvalidOperationException>(refused).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_one_text_value_is_made_again_through_its_constructor_taking_the_text()
    {
        var make = OneTextValue.Maker<StrongroomToken>();

        var made = make("h:abc");

        Assert.Equal("h:abc", made.Hash);
    }

    // What the column holds, read past the model's converters.
    private async Task<string?> Column(string name, string column)
    {
        await using var connection = new SqliteConnection(_sqlite.ConnectionString);
        await connection.OpenAsync(Cancel);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT \"{column}\" FROM \"{await Table()}\" WHERE \"Name\" = $name";
        command.Parameters.AddWithValue("$name", name);
        return await command.ExecuteScalarAsync(Cancel) as string;
    }

    // Puts text into the column past the model's converters, as a column held before it was a secret.
    private async Task Overwrite(string name, string column, string text)
    {
        await using var connection = new SqliteConnection(_sqlite.ConnectionString);
        await connection.OpenAsync(Cancel);
        await using var command = connection.CreateCommand();
        command.CommandText = $"UPDATE \"{await Table()}\" SET \"{column}\" = $text WHERE \"Name\" = $name";
        command.Parameters.AddWithValue("$text", text);
        command.Parameters.AddWithValue("$name", name);
        await command.ExecuteNonQueryAsync(Cancel);
    }

    private async Task<string> Table()
    {
        await using var db = Fresh();
        return db.Model.FindEntityType(typeof(Strongroom))!.GetTableName()!;
    }

    private RaskDbContext Fresh() =>
        new(OptionsLayout.LikeAddDbContext<RaskDbContext>().UseSqlite(_sqlite.ConnectionString).Options);

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    // Not in the model: a step over it is refused.
    private sealed class Unmapped
    {
        public StrongroomKey? Key { get; init; }
    }

    // A key ring a test can rotate and revoke: each ciphertext names the key it was made under.
    private sealed class RingSecrets : ISecrets
    {
        public int Current { get; set; } = 1;

        public int Revoked { get; set; }

        public string Protect(string plaintext) =>
            $"enc:{Current}:{Guid.NewGuid():N}:{Convert.ToBase64String(Encoding.UTF8.GetBytes(plaintext))}";

        public string Unprotect(string stored)
        {
            if (stored.Split(':') is not ["enc", var key, _, var text] || !int.TryParse(key, out var version) || version == Revoked)
            {
                throw new CryptographicException("Not a ciphertext this ring opens.");
            }

            return Encoding.UTF8.GetString(Convert.FromBase64String(text));
        }
    }
}
