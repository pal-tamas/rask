using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
// The shared framework has a Microsoft.AspNetCore.DataProtection.Secret too.
using Secret = Rask.Values.Secret;

namespace Rask.Data.Tests;

public sealed partial record StrongboxKey : Secret;

public sealed partial record StrongboxAccess : SecretHash;

public sealed class Strongbox : Aggregate<Guid>
{
    private Strongbox() { }

    public string Name { get; private set; } = "";

    public StrongboxKey? Key { get; private set; }

    public StrongboxAccess? Access { get; private set; }

    public static Strongbox Called(string name, string key, string access) =>
        new() { Id = Guid.NewGuid(), Name = name, Key = StrongboxKey.Create(key), Access = StrongboxAccess.Create(access) };
}

/// <summary>
///     A <c>Secret</c> column holds a ciphertext of the host's Data Protection key ring, made anew each write, opened only
///     by that ring — after a rotation too — and a <c>SecretHash</c> column the hash a presented key finds its row by. The
///     data steps move a column that held plain text into either.
/// </summary>
public sealed class SecretColumnTests : IDisposable
{
    private const string Access = "ak_0123456789abcdef0123456789abcdef";

    private readonly InMemorySqlite _sqlite = new();
    private readonly DirectoryInfo _ring = Directory.CreateTempSubdirectory("rask-keys-");
    private readonly ServiceProvider _keys;

    // A key ring of the test's own, on disk so it can be rotated, for its flow alone.
    public SecretColumnTests()
    {
        _keys = KeyRing(_ring);
        SecretKeeping.UseInFlow(_keys.GetRequiredService<IDataProtectionProvider>());
    }

    public void Dispose()
    {
        _keys.Dispose();
        _sqlite.Dispose();
        _ring.Delete(recursive: true);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_secret_is_written_as_a_new_ciphertext_each_time_and_read_back_as_its_text()
    {
        await using var database = await StartDatabaseAsync();
        var one = Strongbox.Called("one", "s3cr3t", Access);
        var two = Strongbox.Called("two", "s3cr3t", Access);
        database.Context.AddRange(one, two);
        await database.Context.SaveChangesAsync(Cancel);

        var (first, second) = (await Column(one.Id, "Key"), await Column(two.Id, "Key"));
        await using var fresh = Fresh();
        var loaded = await fresh.Set<Strongbox>().SingleAsync(v => v.Name == "one", Cancel);

        Assert.DoesNotContain("s3cr3t", first, StringComparison.Ordinal);
        Assert.NotEqual(first, second);
        Assert.Equal("s3cr3t", loaded.Key!.Reveal());
    }

    [Fact]
    public async Task A_secret_written_with_another_key_ring_does_not_open()
    {
        await using var database = await StartDatabaseAsync();
        database.Context.Add(Strongbox.Called("one", "s3cr3t", Access));
        await database.Context.SaveChangesAsync(Cancel);

        var other = Directory.CreateTempSubdirectory("rask-keys-");
        using var stranger = KeyRing(other);
        SecretKeeping.UseInFlow(stranger.GetRequiredService<IDataProtectionProvider>());
        await using var fresh = Fresh();
        var refused = await Record.ExceptionAsync(() => fresh.Set<Strongbox>().SingleAsync(Cancel));
        other.Delete(recursive: true);

        Assert.NotNull(refused);
        Assert.Contains(Chain(refused), static e => e is CryptographicException);
    }

    [Fact]
    public async Task A_rotated_key_ring_still_opens_what_it_wrote_and_reencrypting_frees_the_old_key()
    {
        await using var database = await StartDatabaseAsync();
        using var bound = database.Bind();
        var vault = Strongbox.Called("one", "s3cr3t", Access);
        database.Context.Add(vault);
        await database.Context.SaveChangesAsync(Cancel);
        var manager = _keys.GetRequiredService<IKeyManager>();
        var old = manager.GetAllKeys().Single().KeyId;

        manager.CreateNewKey(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(90));
        var afterRotation = await Revealed();
        var before = await Column(vault.Id, "Key");
        var moved = await Secrets.Reencrypt((Strongbox v) => v.Key, Cancel);
        manager.RevokeKey(old, "rotated out");
        var afterRevocation = await Revealed();

        Assert.Equal("s3cr3t", afterRotation);
        Assert.Equal(1, moved);
        Assert.NotEqual(before, await Column(vault.Id, "Key"));
        Assert.Equal("s3cr3t", afterRevocation);
    }

    [Fact]
    public async Task A_column_of_plain_text_is_encrypted_once_by_its_data_step()
    {
        await using var database = await StartDatabaseAsync();
        using var bound = database.Bind();
        var vault = Strongbox.Called("one", "ignored", Access);
        database.Context.Add(vault);
        await database.Context.SaveChangesAsync(Cancel);
        await Overwrite(vault.Id, "Key", "pk_plain");

        var first = await Secrets.Encrypt((Strongbox v) => v.Key, Cancel);
        var second = await Secrets.Encrypt((Strongbox v) => v.Key, Cancel);
        var stored = await Column(vault.Id, "Key");

        Assert.Equal((1, 0), (first, second));
        Assert.DoesNotContain("pk_plain", stored, StringComparison.Ordinal);
        Assert.Equal("pk_plain", await Revealed());
    }

    [Fact]
    public async Task A_column_of_plain_keys_is_hashed_once_by_its_data_step_and_found_by_the_key()
    {
        await using var database = await StartDatabaseAsync();
        using var bound = database.Bind();
        var vault = Strongbox.Called("one", "s3cr3t", "ak_ffffffffffffffffffffffffffffffff");
        database.Context.Add(vault);
        await database.Context.SaveChangesAsync(Cancel);
        await Overwrite(vault.Id, "Access", Access);

        var first = await Secrets.Hash((Strongbox v) => v.Access, Cancel);
        var second = await Secrets.Hash((Strongbox v) => v.Access, Cancel);
        await using var fresh = Fresh();
        var found = await fresh.Set<Strongbox>().Where(v => v.Access == StrongboxAccess.Of(Access)).Select(v => v.Name).SingleAsync(Cancel);
        var loaded = await fresh.Set<Strongbox>().SingleAsync(Cancel);

        Assert.Equal((1, 0), (first, second));
        Assert.Equal(64, (await Column(vault.Id, "Access")).Length);
        Assert.Equal("one", found);
        Assert.True(loaded.Access!.Matches(Access));
    }

    [Fact]
    public void The_read_face_leaves_the_secret_out_and_keeps_the_hash_to_find_a_row_by()
    {
        var face = typeof(StrongboxRead);

        var (key, access) = (face.GetProperty(nameof(Strongbox.Key)), face.GetProperty(nameof(Strongbox.Access)));

        Assert.Null(key);
        Assert.Equal(typeof(StrongboxAccess), access?.PropertyType);
    }

    private static ServiceProvider KeyRing(DirectoryInfo directory)
    {
        var services = new ServiceCollection();
        services.AddDataProtection().PersistKeysToFileSystem(directory).SetApplicationName("rask-secret-tests");
        return services.BuildServiceProvider();
    }

    private static IEnumerable<Exception> Chain(Exception? e)
    {
        for (; e is not null; e = e.InnerException)
        {
            yield return e;
        }
    }

    private async Task<string> Revealed()
    {
        await using var fresh = Fresh();
        return (await fresh.Set<Strongbox>().SingleAsync(Cancel)).Key!.Reveal();
    }

    private async Task<string> Column(Guid id, string column)
    {
        await using var command = await Command($"SELECT \"{column}\" FROM \"{{0}}\" WHERE \"Id\" = $id", id);
        return (string)(await command.ExecuteScalarAsync(Cancel))!;
    }

    private async Task Overwrite(Guid id, string column, string text)
    {
        await using var command = await Command($"UPDATE \"{{0}}\" SET \"{column}\" = $text WHERE \"Id\" = $id", id);
        command.Parameters.AddWithValue("$text", text);
        await command.ExecuteNonQueryAsync(Cancel);
    }

    private async Task<SqliteCommand> Command(string sql, Guid id)
    {
        string table;
        await using (var db = Fresh())
        {
            table = db.Model.FindEntityType(typeof(Strongbox))!.GetTableName()!;
        }

        var connection = new SqliteConnection(_sqlite.ConnectionString);
        await connection.OpenAsync(Cancel);
        var command = connection.CreateCommand();
        command.CommandText = string.Format(System.Globalization.CultureInfo.InvariantCulture, sql, table);
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Disposed += (_, _) => connection.Dispose();
        return command;
    }

    private RaskDbContext Fresh() =>
        new(OptionsLayout.LikeAddDbContext<RaskDbContext>().UseSqlite(_sqlite.ConnectionString).Options);

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
