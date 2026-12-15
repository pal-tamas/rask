using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

public sealed partial record MemberPassword(string Value) : Password(Value, MaxLength: 64, New: true);

public sealed class PasswordMember : Aggregate<Guid>
{
    private PasswordMember() { }

    public string Name { get; private set; } = "";

    public MemberPassword Password { get; private set; }

    public static PasswordMember Join(string name, MemberPassword password) => new() { Name = name, Password = password };

    public void Update(MemberPassword password) => Password = password;

    public bool Accepts(string typed) => Password.Matches(typed);
}

/// <summary>
///     A password an aggregate holds is stored as its hash — never the password — and one read back answers
///     <c>Matches</c> against that hash; handed back as it was read, the hash is kept.
/// </summary>
public sealed class PasswordColumnTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    // The test's own hasher, for its flow alone: the constructor runs in the flow the test does.
    public PasswordColumnTests() => PasswordKeeping.UseInFlow(new SaltedHashes());

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_password_is_stored_as_its_hash_and_matches_only_itself_once_read_back()
    {
        await using var database = await StartDatabaseAsync();
        var member = PasswordMember.Join("ada", MemberPassword.Create("correct horse"));
        database.Context.Add(member);
        await database.Context.SaveChangesAsync(Cancel);

        var stored = await Column(member.Id);
        await using var fresh = Fresh();
        var loaded = await fresh.Set<PasswordMember>().SingleAsync(Cancel);

        Assert.DoesNotContain("correct horse", stored, StringComparison.Ordinal);
        Assert.StartsWith("hash:", stored, StringComparison.Ordinal);
        Assert.True(loaded.Accepts("correct horse"));
        Assert.False(loaded.Accepts("wrong"));
        Assert.Equal("••••", loaded.Password.ToString());
    }

    [Fact]
    public async Task A_password_handed_back_as_it_was_read_keeps_its_hash_and_a_new_one_replaces_it()
    {
        await using var database = await StartDatabaseAsync();
        database.Context.Add(PasswordMember.Join("ada", MemberPassword.Create("first one")));
        await database.Context.SaveChangesAsync(Cancel);
        await using var fresh = Fresh();
        var loaded = await fresh.Set<PasswordMember>().SingleAsync(Cancel);
        var before = await Column(loaded.Id);

        loaded.Update(loaded.Password);
        await fresh.SaveChangesAsync(Cancel);
        var kept = await Column(loaded.Id);
        loaded.Update(MemberPassword.Create("second one"));
        await fresh.SaveChangesAsync(Cancel);
        await using var again = Fresh();
        var replaced = await again.Set<PasswordMember>().SingleAsync(Cancel);

        Assert.Equal(before, kept);
        Assert.True(replaced.Accepts("second one"));
        Assert.False(replaced.Accepts("first one"));
    }

    private async Task<string> Column(Guid id)
    {
        string table;
        await using (var db = Fresh())
        {
            table = db.Model.FindEntityType(typeof(PasswordMember))!.GetTableName()!;
        }

        await using var connection = new SqliteConnection(_sqlite.ConnectionString);
        await connection.OpenAsync(Cancel);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT \"Password\" FROM \"{table}\" WHERE \"Id\" = $id";
        command.Parameters.AddWithValue("$id", id.ToString());
        return (string)(await command.ExecuteScalarAsync(Cancel))!;
    }

    private RaskDbContext Fresh() =>
        new(OptionsLayout.LikeAddDbContext<RaskDbContext>().UseSqlite(_sqlite.ConnectionString).Options);

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    // A salted hash the test can read: a new salt each time, so two hashes of one password differ.
    private sealed class SaltedHashes : IPasswordHashes
    {
        public string Hash(string password)
        {
            var salt = Guid.NewGuid().ToString("N");
            return "hash:" + salt + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(salt + password)));
        }

        public bool Verify(string hash, string typed)
        {
            var parts = hash.Split(':');
            return parts.Length == 3 &&
                   string.Equals(parts[2], Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(parts[1] + typed))), StringComparison.Ordinal);
        }
    }
}
