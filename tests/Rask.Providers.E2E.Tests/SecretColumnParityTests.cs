using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Rask.Auth;

namespace Rask.Providers.E2E.Tests;

public sealed partial record StrongboxKey(string Value) : Secret;

public sealed partial record StrongboxPassword(string Value) : Password(Value, MaxLength: 64);

public sealed class Strongbox : Aggregate<Guid>
{
    private Strongbox() { }

    public string Name { get; private set; } = "";

    public StrongboxKey? Key { get; private set; }

    public StrongboxPassword Password { get; private set; }

    public SecretToken? Token { get; private set; }

    public static Strongbox Called(string name, StrongboxKey? key, string password) =>
        new() { Name = name, Key = key, Password = StrongboxPassword.Create(password), Token = key is null ? null : SecretToken.Of("tok-" + name) };

    public bool Accepts(string typed) => Password.Matches(typed);
}

public sealed class StrongboxDbContext(DbContextOptions<StrongboxDbContext> options) : DbContext(options)
{
    public const string Schema = "secret_columns";

    public DbSet<Strongbox> Boxes => Set<Strongbox>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Its own schema, because these tests share one PostgreSQL database with every other class here.
        modelBuilder.Entity<Strongbox>(b => b.ToTable("Strongbox", Database.IsSqlite() ? null : Schema));
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>
///     A <c>Secret</c> column holds a ciphertext made anew on each write and read back as its text, a <c>Password</c>
///     column its hash, on every provider; and the data steps <c>Secrets.Encrypt</c> and <c>Secrets.Reencrypt</c> move a
///     column of plain text into ciphertexts, and ciphertexts onto the key ring's current key, and <c>Secrets.Hash</c> a
///     column of plain tokens into a <c>SecretToken</c>'s hashes, row by row in SQL of each provider's own.
/// </summary>
public abstract class SecretColumnParityTests : ParityTests<StrongboxDbContext>
{
    private readonly RingSecrets _ring = new();

    // The test's own key ring and hasher, for its flow alone: the constructor runs in the flow the test does.
    protected SecretColumnParityTests(ProviderLeg leg)
        : base(leg)
    {
        SecretKeeping.UseInFlow(_ring);
        PasswordKeeping.UseInFlow(new MarkedHashes());
    }

    [Fact]
    public async Task A_secret_is_a_new_ciphertext_each_write_and_reads_back_as_its_text_and_a_null_stays_null()
    {
        RequireServer();
        var (one, two, none) = await SeedAsync(("one", "s3cr3t"), ("two", "s3cr3t"), ("none", null));

        var (first, second, empty) = (await ColumnAsync(one, "Key"), await ColumnAsync(two, "Key"), await ColumnAsync(none, "Key"));
        await using var db = Open();
        var loaded = await db.Boxes.OrderBy(b => b.Name).ToListAsync(Ct);

        Assert.DoesNotContain("s3cr3t", first, StringComparison.Ordinal);
        Assert.NotEqual(first, second);
        Assert.Null(empty);
        Assert.Equal(new string?[] { null, "s3cr3t", "s3cr3t" }, loaded.Select(static b => b.Key?.Reveal()));
    }

    [Fact]
    public async Task A_secret_whose_key_is_gone_from_the_ring_does_not_open()
    {
        RequireServer();
        await SeedAsync(("one", "s3cr3t"));

        _ring.Revoke(1);
        await using var db = Open();
        var refused = await Record.ExceptionAsync(() => db.Boxes.SingleAsync(Ct));

        Assert.NotNull(refused);
        Assert.Contains(Chain(refused), static e => e is CryptographicException);
    }

    [Fact]
    public async Task A_password_is_stored_as_its_hash_and_matches_only_itself_once_read_back()
    {
        RequireServer();
        var (one, _, _) = await SeedAsync(("one", "s3cr3t"));

        var stored = await ColumnAsync(one, "Password");
        await using var db = Open();
        var loaded = await db.Boxes.SingleAsync(Ct);

        Assert.StartsWith("hash:", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("pw-one", stored, StringComparison.Ordinal);
        Assert.True(loaded.Accepts("pw-one"));
        Assert.False(loaded.Accepts("pw-two"));
    }

    [Fact]
    public async Task A_column_of_plain_text_is_encrypted_once_by_its_data_step_and_a_null_is_left()
    {
        RequireServer();
        var (one, _, _) = await SeedAsync(("one", "ignored"), ("none", null));
        await OverwriteAsync(one, "Key", "pk_plain");

        var first = await OnTheSurface(() => Secrets.Encrypt((Strongbox b) => b.Key, Ct));
        var second = await OnTheSurface(() => Secrets.Encrypt((Strongbox b) => b.Key, Ct));
        var stored = await ColumnAsync(one, "Key");
        await using var db = Open();
        var loaded = await db.Boxes.SingleAsync(b => b.Name == "one", Ct);

        Assert.Equal((1, 0), (first, second));
        Assert.DoesNotContain("pk_plain", stored, StringComparison.Ordinal);
        Assert.Equal("pk_plain", loaded.Key!.Reveal());
    }

    [Fact]
    public async Task Reencrypting_moves_every_secret_onto_the_current_key_so_the_old_one_can_be_revoked()
    {
        RequireServer();
        var (one, two, _) = await SeedAsync(("one", "k-one"), ("two", "k-two"), ("none", null));
        var before = await ColumnAsync(one, "Key");

        _ring.Rotate();
        var moved = await OnTheSurface(() => Secrets.Reencrypt((Strongbox b) => b.Key, Ct));
        _ring.Revoke(1);
        var after = (await ColumnAsync(one, "Key"), await ColumnAsync(two, "Key"));
        await using var db = Open();
        var loaded = await db.Boxes.Where(b => b.Key != null).OrderBy(b => b.Name).ToListAsync(Ct);

        Assert.Equal(2, moved);
        Assert.NotEqual(before, after.Item1);
        Assert.All(new[] { after.Item1, after.Item2 }, static c => Assert.StartsWith("enc:v2:", c, StringComparison.Ordinal));
        Assert.Equal(new[] { "k-one", "k-two" }, loaded.Select(static b => b.Key!.Reveal()));
    }

    [Fact]
    public async Task Reencrypting_a_column_with_a_row_that_does_not_open_refuses_and_writes_nothing()
    {
        RequireServer();
        var (one, two, _) = await SeedAsync(("one", "k-one"), ("two", "k-two"));
        await OverwriteAsync(two, "Key", "pk_plain");
        var before = await ColumnAsync(one, "Key");

        _ring.Rotate();
        var refused = await Record.ExceptionAsync(() => OnTheSurface(() => Secrets.Reencrypt((Strongbox b) => b.Key, Ct)));

        Assert.IsAssignableFrom<CryptographicException>(refused);
        Assert.Equal(before, await ColumnAsync(one, "Key"));
        Assert.Equal("pk_plain", await ColumnAsync(two, "Key"));
    }

    [Fact]
    public async Task A_data_step_given_anything_but_a_property_of_the_entity_is_refused()
    {
        RequireServer();
        await SeedAsync(("one", "k-one"));

        var refused = await Record.ExceptionAsync(() => OnTheSurface(() => Secrets.Encrypt((Strongbox b) => StrongboxKey.Create("made"), Ct)));
        var unmapped = await Record.ExceptionAsync(() => OnTheSurface(() => Secrets.Encrypt((Unmapped u) => u.Key, Ct)));

        Assert.Contains("(Partner p) => p.ApiKey", Assert.IsType<ArgumentException>(refused).Message, StringComparison.Ordinal);
        Assert.Contains("is no entity of the model", Assert.IsType<ArgumentException>(unmapped).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_column_of_plain_tokens_is_hashed_once_by_its_data_step_and_found_by_the_token()
    {
        RequireServer();
        var (one, two, none) = await SeedAsync(("one", "k-one"), ("two", "k-two"), ("none", null));
        await OverwriteAsync(one, "Token", "tok_plain");
        var kept = await ColumnAsync(two, "Token");

        var first = await OnTheSurface(() => Secrets.Hash((Strongbox b) => b.Token, Ct));
        var second = await OnTheSurface(() => Secrets.Hash((Strongbox b) => b.Token, Ct));
        await using var db = Open();
        var found = await db.Boxes.Where(b => b.Token == SecretToken.Of("tok_plain")).Select(b => b.Name).SingleAsync(Ct);
        var other = await db.Boxes.Where(b => b.Token == SecretToken.Of("tok-two")).Select(b => b.Name).SingleAsync(Ct);

        Assert.Equal((1, 0), (first, second));
        Assert.Equal(("one", "two"), (found, other));
        Assert.Equal(kept, await ColumnAsync(two, "Token"));
        Assert.Null(await ColumnAsync(none, "Token"));
    }

    [Fact]
    public async Task A_hash_data_step_given_anything_but_a_column_of_the_entity_is_refused_and_writes_nothing()
    {
        RequireServer();
        var (one, _, _) = await SeedAsync(("one", "k-one"));
        var before = await ColumnAsync(one, "Token");

        var refused = await Record.ExceptionAsync(() => OnTheSurface(() => Secrets.Hash((Strongbox b) => SecretToken.Of("made"), Ct)));
        var unmapped = await Record.ExceptionAsync(() => OnTheSurface(() => Secrets.Hash((Unmapped u) => u.Token, Ct)));

        Assert.Contains("(Partner p) => p.ApiKey", Assert.IsType<ArgumentException>(refused).Message, StringComparison.Ordinal);
        Assert.Contains("is no entity of the model", Assert.IsType<ArgumentException>(unmapped).Message, StringComparison.Ordinal);
        Assert.Equal(before, await ColumnAsync(one, "Token"));
    }

    private protected override StrongboxDbContext Open() => Leg.Open<StrongboxDbContext>(o => new StrongboxDbContext(o));

    private static IEnumerable<Exception> Chain(Exception? error)
    {
        for (; error is not null; error = error.InnerException)
        {
            yield return error;
        }
    }

    private async Task<(Guid, Guid, Guid)> SeedAsync(params (string Name, string? Key)[] boxes)
    {
        var made = boxes.Select(static b => Strongbox.Called(b.Name, b.Key is null ? null : StrongboxKey.Create(b.Key), "pw-" + b.Name)).ToList();
        await using var db = Open();
        db.Boxes.AddRange(made);
        await db.SaveChangesAsync(Ct);
        return (made[0].Id, made.ElementAtOrDefault(1)?.Id ?? Guid.Empty, made.ElementAtOrDefault(2)?.Id ?? Guid.Empty);
    }

    // What the column holds, read past the model's converters.
    private async Task<string?> ColumnAsync(Guid id, string property)
    {
        await using var db = Open();
        var (table, key, column) = Names(db, property);
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(Ct);
        await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // the names are the model's, delimited by the provider; the id is a parameter
        command.CommandText = $"SELECT {column} FROM {table} WHERE {key} = @id";
#pragma warning restore CA2100
        AddId(command, db, id);
        return await command.ExecuteScalarAsync(Ct) is string text ? text : null;
    }

    // Puts text into the column past the model's converters, as a column held before it was a secret.
    private async Task OverwriteAsync(Guid id, string property, string text)
    {
        await using var db = Open();
        var (table, key, column) = Names(db, property);
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(Ct);
        await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // the names are the model's, delimited by the provider; the values are parameters
        command.CommandText = $"UPDATE {table} SET {column} = @text WHERE {key} = @id";
#pragma warning restore CA2100
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@text";
        parameter.Value = text;
        command.Parameters.Add(parameter);
        AddId(command, db, id);
        await command.ExecuteNonQueryAsync(Ct);
    }

    // SQLite keeps a Guid as its text; the servers as a uniqueidentifier and a uuid.
    private static void AddId(System.Data.Common.DbCommand command, DbContext db, Guid id)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@id";
        parameter.Value = db.Database.IsSqlite() ? id.ToString().ToUpperInvariant() : id;
        command.Parameters.Add(parameter);
    }

    private static (string Table, string Key, string Column) Names(DbContext db, string property)
    {
        var entity = db.Model.FindEntityType(typeof(Strongbox))!;
        var table = StoreObjectIdentifier.Create(entity, StoreObjectType.Table)!.Value;
        var sql = db.GetService<ISqlGenerationHelper>();
        return (
            sql.DelimitIdentifier(table.Name, table.Schema),
            sql.DelimitIdentifier(entity.FindPrimaryKey()!.Properties[0].GetColumnName(table)!),
            sql.DelimitIdentifier(entity.FindProperty(property)!.GetColumnName(table)!));
    }

    // Not in the model: a data step over it is refused.
    private sealed class Unmapped
    {
        public StrongboxKey? Key { get; init; }

        public SecretToken? Token { get; init; }
    }

    // A key ring a test can rotate and revoke: each ciphertext names the key it was made under and a nonce of its own.
    private sealed class RingSecrets : ISecrets
    {
        private readonly HashSet<int> _revoked = [];
        private int _current = 1;

        public void Rotate() => _current++;

        public void Revoke(int key) => _revoked.Add(key);

        public string Protect(string plaintext) =>
            $"enc:v{_current}:{Guid.NewGuid():N}:{Convert.ToBase64String(Encoding.UTF8.GetBytes(plaintext))}";

        public string Unprotect(string stored)
        {
            var parts = stored.Split(':');
            if (parts is not ["enc", ['v', .. var key], _, var text] || !int.TryParse(key, out var version))
            {
                throw new CryptographicException("Not a ciphertext of this ring.");
            }

            return _revoked.Contains(version)
                ? throw new CryptographicException("The key it was made under is revoked.")
                : Encoding.UTF8.GetString(Convert.FromBase64String(text));
        }
    }

    // A hasher a test can read: what it stores is no password.
    private sealed class MarkedHashes : IPasswordHashes
    {
        public string Hash(string password) => "hash:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password)));

        public bool Verify(string hash, string typed) => string.Equals(hash, Hash(typed), StringComparison.Ordinal);
    }
}

public sealed class SqliteSecretColumnParityTests() : SecretColumnParityTests(ProviderLeg.Sqlite("secret-columns"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerSecretColumnParityTests() : SecretColumnParityTests(ProviderLeg.SqlServer("rask_e2e_secret_columns"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresSecretColumnParityTests() : SecretColumnParityTests(ProviderLeg.Postgres(StrongboxDbContext.Schema));
