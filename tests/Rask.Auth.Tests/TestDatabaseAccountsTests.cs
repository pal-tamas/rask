using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;
using Rask.Testing;
using Rask.Tests.Shared;
using Rask.Values;
using Rask.Wire;

namespace Rask.Auth.Tests;

/// <summary>
///     Rask.Auth in a <c>TestDatabase</c>: an app's unit test creates accounts with <c>Accounts.Create</c> and signs in with
///     the app's own <c>await User.SignIn(name, password)</c>, as its pages do, on the app's settings and the test's clock.
/// </summary>
public sealed class TestDatabaseAccountsTests : IDisposable
{
    private const string Password = "Password1";
    private const string Ann = "ann@x.io";

    private static readonly Guid Acme = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_right_password_signs_the_test_in_as_the_account_with_a_session_of_its_own()
    {
        await using var database = await StartAsync();
        var ann = await CreateAsync(database, Ann);

        var result = await TestUser.SignIn(Ann, Password);

        Assert.True(result.Succeeded, $"{result.Error} {result.Message}");
        Assert.Equal(ann.Id, TestUser.Current?.Id);
        Assert.Equal(1, await SessionsOfAsync(database, ann));
    }

    [Fact]
    public async Task A_wrong_password_reads_like_a_name_nobody_has_and_signs_nobody_in()
    {
        await using var database = await StartAsync();
        await CreateAsync(database, Ann);

        var wrong = await TestUser.SignIn(Ann, "WrongPassword1");
        var unknown = await TestUser.SignIn("nobody@x.io", Password);

        Assert.Equal(AuthError.InvalidCredentials, wrong.Error);
        Assert.Equal(wrong.Error, unknown.Error);
        Assert.Equal(wrong.Message, unknown.Message);
        Assert.Null(TestUser.Current);
    }

    [Fact]
    public async Task Too_many_wrong_passwords_hold_back_even_the_right_one()
    {
        await using var database = await StartAsync();
        await CreateAsync(database, Ann);

        for (var i = 0; i < 5; i++)
        {
            await TestUser.SignIn(Ann, "WrongPassword1");
        }
        var right = await TestUser.SignIn(Ann, Password);

        Assert.Equal(AuthError.TooManyAttempts, right.Error);
        Assert.Null(TestUser.Current);
    }

    [Fact]
    public async Task An_administrator_who_acts_in_a_tenant_works_in_it()
    {
        await using var database = await StartAsync();
        await CreateAsync(database, "boss@x.io", Role.Admin);
        await TestUser.SignIn("boss@x.io", Password);

        var chosen = await TestUser.ActInTenant(Acme);

        Assert.True(chosen.Succeeded, $"{chosen.Error} {chosen.Message}");
        Assert.Equal(Acme, TenantInFlight.Key);
    }

    [Fact]
    public async Task Signing_out_ends_the_session_and_leaves_nobody_signed_in()
    {
        await using var database = await StartAsync();
        var ann = await CreateAsync(database, Ann);
        await TestUser.SignIn(Ann, Password);

        await TestUser.SignOut();

        Assert.Null(TestUser.Current);
        Assert.Equal(0, await SessionsOfAsync(database, ann));
    }

    [Fact]
    public async Task A_password_an_administrator_sets_ends_the_account_s_sessions_and_is_the_one_that_signs_in()
    {
        await using var database = await StartAsync();
        var ann = await CreateAsync(database, Ann);
        await TestUser.SignIn(Ann, Password);

        var set = await AsAdministrator(() => Accounts.SetPassword(ann.Id, "NewPassword1"));

        Assert.True(set.Succeeded, $"{set.Error} {set.Message}");
        Assert.Equal(0, await SessionsOfAsync(database, ann));
        Assert.Equal(AuthError.InvalidCredentials, (await TestUser.SignIn(Ann, Password)).Error);
        Assert.True((await TestUser.SignIn(Ann, "NewPassword1")).Succeeded);
    }

    [Fact]
    public async Task The_app_s_settings_and_the_test_s_clock_decide_when_a_session_ends()
    {
        using var zone = AmbientClock.UseZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest"));
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 7, 22, 50, 0, TimeSpan.Zero));
        var settings = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:Auth:ExpireDailyAt"] = "00:00" })
            .Build();
        await using var database = await StartAsync(clock, s => s.AddSingleton<IConfiguration>(settings));
        var ann = await CreateAsync(database, Ann);

        await TestUser.SignIn(Ann, Password);

        var session = await database.Context.Set<Session>().SingleAsync(s => s.UserId == ann.Id, Cancel);
        Assert.Equal(new DateTimeOffset(2026, 12, 7, 23, 0, 0, TimeSpan.Zero), session.ExpiresAt.Utc);
    }

    private Task<TestDatabase<AccountsDbContext>> StartAsync(TimeProvider? clock = null, Action<IServiceCollection>? services = null) =>
        TestDatabase.Start<AccountsDbContext>(o => o.UseSqlite(_sqlite.ConnectionString), clock, services, cancellationToken: Cancel);

    // An account made as an administrator makes one: in a call of its own, so the administrator it signs in for it is
    // gone again when it returns.
    private static async Task<TestUser> CreateAsync(TestDatabase<AccountsDbContext> database, string name, params Role[] roles)
    {
        var created = await AsAdministrator(() => Accounts.Create<TestUser>(name, Password, user =>
        {
            foreach (var role in roles)
            {
                user.GrantRole(role);
            }
        }));
        Assert.True(created.Succeeded, $"{created.Error} {created.Message}");

        return await database.Context.Set<TestUser>().AsNoTracking().SingleAsync(u => u.Email == name, Cancel);
    }

    private static async Task<T> AsAdministrator<T>(Func<Task<T>> work)
    {
        TestUser.SignIn("root@x.io", Role.Admin);
        return await work();
    }

    // The sessions still live: an ended one keeps its row a day for the device list, expired at the moment it ended.
    private static Task<int> SessionsOfAsync(TestDatabase<AccountsDbContext> database, TestUser user)
    {
        var now = Timestamp.At(Clock.Now);
        return database.Context.Set<Session>().CountAsync(s => s.UserId == user.Id && s.ExpiresAt > now, Cancel);
    }
}

/// <summary>A context that maps the account tables, as a RaskApp's does.</summary>
public sealed class AccountsDbContext(DbContextOptions<AccountsDbContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddRaskAuth();
    }
}
