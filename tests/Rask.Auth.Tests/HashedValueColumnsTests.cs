using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Rask.Auth.Tests;

/// <summary>
///     A <see cref="PasswordHash" /> and a <see cref="SecretToken" /> on an aggregate are each one text column of the hash,
///     through the conversion the generated model registers: written and read back on SQLite, looked up by a presented
///     token, and shaped on SQL Server as the converters say — proved there without a server.
/// </summary>
public sealed class HashedValueColumnsTests : IDisposable
{
    private const string Password = "correct horse battery staple";
    private const string OfflineSqlServer = "Server=(local);Database=rask_model_only;Trusted_Connection=True";

    private readonly InMemorySqlite _sqlite = new();

    public HashedValueColumnsTests() => PasswordHashers.UseInFlow(new PasswordHasher(iterations: 1_000));

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_password_hash_is_stored_as_its_text_and_read_back_accepting_the_password()
    {
        await using var db = await CreatedAsync();
        var member = Member.Join("kovacs", Password);
        db.Add(member);
        await db.SaveChangesAsync(Cancel);

        var column = await ScalarAsync("SELECT password FROM members");
        await using var fresh = Fresh();
        var loaded = await fresh.Set<Member>().SingleAsync(Cancel);

        Assert.Equal(member.Password.Encoded, column);
        Assert.Equal(member.Password, loaded.Password);
        Assert.True(loaded.SignsInWith(Password));
        Assert.False(loaded.SignsInWith("wrong"));
    }

    [Fact]
    public async Task A_bcrypt_hash_already_in_the_column_signs_in_and_is_saved_renewed()
    {
        await using var db = await CreatedAsync();
        db.Add(Member.CarriedOver("kovacs", PasswordHash.Stored(BCrypt.Net.BCrypt.HashPassword(Password, 4))));
        await db.SaveChangesAsync(Cancel);

        await using (var signIn = Fresh())
        {
            var member = await signIn.Set<Member>().SingleAsync(Cancel);
            Assert.True(member.SignsInWith(Password));
            await signIn.SaveChangesAsync(Cancel);
        }

        var column = await ScalarAsync("SELECT password FROM members");
        Assert.StartsWith("$rask$pbkdf2-sha256$", column, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_presented_token_finds_its_key_by_the_hash_and_a_wrong_one_finds_none()
    {
        await using var db = await CreatedAsync();
        var (key, token) = ApiKey.Issue("partner");
        db.Add(key);
        db.Add(ApiKey.Issue("other").Key);
        await db.SaveChangesAsync(Cancel);

        await using var fresh = Fresh();
        var found = await fresh.Set<ApiKey>().SingleOrDefaultAsync(k => k.Token == SecretToken.Of(token), Cancel);
        var none = await fresh.Set<ApiKey>().SingleOrDefaultAsync(k => k.Token == SecretToken.Of(token + "x"), Cancel);
        var column = await ScalarAsync("SELECT token FROM api_keys WHERE label = 'partner'");

        Assert.Equal(key.Id, found?.Id);
        Assert.Null(none);
        Assert.Equal(key.Token.Hash, column);
        Assert.DoesNotContain(token, column, StringComparison.Ordinal);
    }

    [Fact]
    public void On_sql_server_the_hash_is_text_of_256_and_the_token_a_fixed_64_character_column()
    {
        using var db = new HashedValuesContext(new DbContextOptionsBuilder<HashedValuesContext>().UseSqlServer(OfflineSqlServer).Options);

        var script = db.Database.GenerateCreateScript();

        Assert.Contains("[password] nvarchar(256) NOT NULL", script, StringComparison.Ordinal);
        Assert.Contains("[token] char(64) NOT NULL", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Through_the_read_face_a_presented_token_finds_its_key()
    {
        await using var database = await Rask.Data.TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Cancel);
        var (key, token) = ApiKey.Issue("partner");
        database.Context.Add(key);
        await database.Context.SaveChangesAsync(Cancel);

        var found = await ApiKey.Where(k => k.Token == SecretToken.Of(token)).FirstOrDefault(Cancel);
        var none = await ApiKey.Where(k => k.Token == SecretToken.Of(token + "x")).FirstOrDefault(Cancel);

        Assert.Equal(key.Id, found?.Id);
        Assert.Equal(key.Token, found?.Token);
        Assert.Null(none);
    }

    [Fact]
    public void The_read_face_leaves_the_password_hash_out_and_keeps_the_token_to_look_up_by()
    {
        var faces = (Member: typeof(MemberRead), Key: typeof(ApiKeyRead));

        var password = faces.Member.GetProperty(nameof(Member.Password));
        var token = faces.Key.GetProperty(nameof(ApiKey.Token));

        Assert.Null(password);
        Assert.Equal(typeof(SecretToken), token?.PropertyType);
    }

    private async Task<HashedValuesContext> CreatedAsync()
    {
        var db = Fresh();
        await db.Database.EnsureCreatedAsync(Cancel);
        return db;
    }

    private HashedValuesContext Fresh() =>
        new(new DbContextOptionsBuilder<HashedValuesContext>().UseSqlite(_sqlite.ConnectionString).Options);

    private async Task<string?> ScalarAsync(string sql)
    {
        await using var connection = new SqliteConnection(_sqlite.ConnectionString);
        await connection.OpenAsync(Cancel);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (string?)await command.ExecuteScalarAsync(Cancel);
    }
}
