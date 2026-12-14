using System.Buffers.Text;
using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Auth.LongKey.Tests;
using Rask.Auth.ProviderTests;
using Rask.Auth.Tests;
using Rask.Data;
using Rask.Providers.E2E.Tests;
using Rask.Values;
using Rask.Wire;
using static Rask.Auth.LongKey.E2E.Tests.LongServer;

namespace Rask.Auth.LongKey.E2E.Tests;

/// <summary>
///     An account keyed by a typed id over a <see cref="long" /> the database numbers — <c>User : Aggregate&lt;UserId&gt;,
///     IUser</c> with <c>UserId(long Value)</c> — on a real SQL Server and a real PostgreSQL: its identity numbering,
///     sign-in, its sessions and passkeys in columns of a bigint, a reset, the throttle, a duplicate, and the numbers past
///     the int range up to the last a long holds.
/// </summary>
public abstract class LongAccountServerTests<TDb>
    where TDb : LongDb
{
    private readonly AuthLeg _leg;

    private protected LongAccountServerTests(AuthLeg leg) => _leg = leg;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_long_account_is_numbered_by_the_identity_and_signs_in_as_its_number()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);

        var second = await harness.Accounts.RegisterAsync("second@rask.test", AdminPassword, firstRunToken: null, client: null, Cancel);
        var first = await harness.Accounts.ValidateAsync(AdminEmail, AdminPassword, client: null, Cancel);

        var admin = await UserAsync(harness, AdminEmail);
        var next = await UserAsync(harness, "second@rask.test");
        Assert.True(first.Result.Succeeded, $"{first.Result.Error} {first.Result.Message}");
        Assert.True(second.Result.Succeeded, $"{second.Result.Error} {second.Result.Message}");
        Assert.True(admin.Id.Value >= 1);
        Assert.True(next.Id.Value > admin.Id.Value);
        Assert.Equal(admin.Id.Value.ToString(CultureInfo.InvariantCulture), first.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(next.Id.Value.ToString(CultureInfo.InvariantCulture), second.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(CurrentKey.ToGuid(admin.Id.Value), AuthPrincipal.UserId(first.Principal));
    }

    [Fact]
    public async Task A_long_account_s_session_resumes_ends_at_sign_out_and_is_kept_in_a_bigint_column()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var held = await harness.SignedInAsync(AdminEmail, AdminPassword);
        var stored = await UserAsync(harness, AdminEmail);

        var resumed = await harness.Sessions.ResumeAsync(SessionOf(held), Cancel);
        var ended = await harness.Accounts.SignOutEverywhereAsync(held, Cancel);
        var after = await harness.Sessions.ResumeAsync(SessionOf(held), Cancel);

        await using var db = harness.NewContext();
        var sessionColumn = await _leg.ColumnTypeAsync(db, typeof(Session), nameof(Session.UserId));
        var passkeyColumn = await _leg.ColumnTypeAsync(db, typeof(Passkey), nameof(Passkey.UserId));
        var userColumn = await _leg.ColumnTypeAsync(db, typeof(User), nameof(User.Id));
        var kept = await _leg.NumbersAsync(db, typeof(Session), nameof(Session.UserId));
        Assert.Equal(stored.Id.Value.ToString(CultureInfo.InvariantCulture), resumed!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(AdminEmail, resumed!.Identity!.Name);
        Assert.Equal(1, ended);
        Assert.Null(after);
        Assert.Equal("bigint", sessionColumn);
        Assert.Equal("bigint", passkeyColumn);
        Assert.Equal("bigint", userColumn);
        Assert.Equal([stored.Id.Value], kept);
    }

    [Fact]
    public async Task A_password_reset_names_the_long_account_by_its_number_and_ends_its_sessions()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var held = await harness.SignedInAsync(AdminEmail, AdminPassword);
        var token = await ResetTokenAsync(harness, AdminEmail);
        var number = held.FindFirstValue(ClaimTypes.NameIdentifier)!;

        var reset = await harness.Accounts.ResetPasswordAsync(number, token, "NewPassword2", Cancel);

        Assert.True(reset.Succeeded, $"{reset.Error} {reset.Message}");
        Assert.Null(await harness.Sessions.ResumeAsync(SessionOf(held), Cancel));
        Assert.True((await harness.Accounts.ValidateAsync(AdminEmail, "NewPassword2", client: null, Cancel)).Result.Succeeded);
        Assert.Equal(AuthError.InvalidToken, (await harness.Accounts.ResetPasswordAsync("not-a-number", token, "OtherPassword3", Cancel)).Error);
    }

    [Fact]
    public async Task Too_many_wrong_passwords_hold_the_client_of_a_long_account()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg, o => o.SignInAttemptsPerMinute = 3);
        for (var i = 0; i < 3; i++)
        {
            await harness.Accounts.ValidateAsync(AdminEmail, "WrongPassword1", "10.0.0.1", Cancel);
        }

        var held = await harness.Accounts.ValidateAsync(AdminEmail, AdminPassword, "10.0.0.1", Cancel);
        var elsewhere = await harness.Accounts.ValidateAsync(AdminEmail, AdminPassword, "10.0.0.2", Cancel);

        Assert.Equal(AuthError.TooManyAttempts, held.Result.Error);
        Assert.True(elsewhere.Result.Succeeded, $"{elsewhere.Result.Error} {elsewhere.Result.Message}");
    }

    [Fact]
    public async Task A_wrong_password_and_an_unknown_name_are_refused_the_same_way()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);

        var wrong = await harness.Accounts.ValidateAsync(AdminEmail, "WrongPassword1", client: null, Cancel);
        var unknown = await harness.Accounts.ValidateAsync("nobody@rask.test", AdminPassword, client: null, Cancel);

        Assert.Equal(AuthError.InvalidCredentials, wrong.Result.Error);
        Assert.Equal(AuthError.InvalidCredentials, unknown.Result.Error);
        Assert.Null(wrong.Principal);
        Assert.Null(unknown.Principal);
    }

    [Fact]
    public async Task A_name_registered_twice_is_a_duplicate_account_and_the_first_stays()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);

        var again = await harness.Accounts.RegisterAsync(AdminEmail, AdminPassword, firstRunToken: null, client: null, Cancel);

        await using var db = harness.NewContext();
        var rows = await db.Set<User>().CountAsync(u => u.Email == AdminEmail, Cancel);
        Assert.Equal(AuthError.DuplicateAccount, again.Result.Error);
        Assert.Null(again.Principal);
        Assert.Equal(1, rows);
    }

    [Fact]
    public async Task The_first_number_past_the_int_range_is_an_account_that_signs_in_and_has_a_session()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        await using (var reseed = harness.NewContext())
        {
            await _leg.ReseedAsync(reseed, typeof(User), int.MaxValue);
        }

        var wide = await harness.Accounts.RegisterAsync("wide@rask.test", AdminPassword, firstRunToken: null, client: null, Cancel);
        var held = await harness.SignedInAsync("wide@rask.test", AdminPassword);
        var resumed = await harness.Sessions.ResumeAsync(SessionOf(held), Cancel);

        var stored = await UserAsync(harness, "wide@rask.test");
        await using var db = harness.NewContext();
        var sessions = await _leg.NumbersAsync(db, typeof(Session), nameof(Session.UserId));
        Assert.True(wide.Result.Succeeded, $"{wide.Result.Error} {wide.Result.Message}");
        Assert.Equal(int.MaxValue + 1L, stored.Id.Value);
        Assert.Equal("2147483648", wide.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("2147483648", resumed!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal([int.MaxValue + 1L], sessions);
    }

    [Fact]
    public async Task The_last_number_a_long_holds_is_an_account_that_signs_in_has_a_session_and_a_passkey()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        await using (var reseed = harness.NewContext())
        {
            await _leg.ReseedAsync(reseed, typeof(User), long.MaxValue - 1);
        }

        var last = await harness.Accounts.RegisterAsync("last@rask.test", AdminPassword, firstRunToken: null, client: null, Cancel);
        var held = await harness.SignedInAsync("last@rask.test", AdminPassword);
        var resumed = await harness.Sessions.ResumeAsync(SessionOf(held), Cancel);
        var stored = await UserAsync(harness, "last@rask.test");
        await using var db = harness.NewContext();
        db.Add(Passkey.Register(CurrentKey.ToGuid(stored.Id.Value), "Laptop", [1, 2, 3], [4, 5, 6], -7, 0, backedUp: false, null, Timestamp.Now));
        await db.SaveChangesAsync(Cancel);

        var sessions = await _leg.NumbersAsync(db, typeof(Session), nameof(Session.UserId));
        var passkeys = await _leg.NumbersAsync(db, typeof(Passkey), nameof(Passkey.UserId));
        Assert.True(last.Result.Succeeded, $"{last.Result.Error} {last.Result.Message}");
        Assert.Equal(long.MaxValue, stored.Id.Value);
        Assert.Equal("9223372036854775807", last.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("9223372036854775807", resumed!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal([long.MaxValue], sessions);
        Assert.Equal([long.MaxValue], passkeys);
    }

    [Fact]
    public async Task A_passkey_is_added_to_the_long_account_and_signs_it_in_with_its_counter_kept()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg, o => o.PublicOrigin = Origin);
        var owner = await ConfirmedAsync(harness);
        var userId = CurrentKey.ToGuid(owner.Id.Value);
        using var authenticator = new TestAuthenticator();
        using var scope = harness.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<User, UserId>>();

        var challenge = await accounts.BeginAddPasskeyAsync(userId, Origin, Cancel);
        var added = await accounts.CompleteAddPasskeyAsync(
            userId,
            authenticator.Register(RelyingPartyId, Origin, Base64Url.DecodeFromChars(challenge!.Challenge), challenge.State, "Laptop"),
            Origin,
            Cancel);
        authenticator.SignCount = 7;
        var asked = accounts.BeginPasskeySignIn(Origin);
        var outcome = await accounts.CompletePasskeySignInAsync(
            authenticator.SignIn(RelyingPartyId, Origin, Base64Url.DecodeFromChars(asked!.Challenge), userId, asked.State),
            Origin,
            client: null,
            Cancel);

        await using var db = harness.NewContext();
        var stored = await db.Set<Passkey>().SingleAsync(Cancel);
        var kept = await _leg.NumbersAsync(db, typeof(Passkey), nameof(Passkey.UserId));
        Assert.True(added.Succeeded, $"{added.Error} {added.Message}");
        Assert.True(outcome.Result.Succeeded, $"{outcome.Result.Error} {outcome.Result.Message}");
        Assert.Equal(owner.Id.Value.ToString(CultureInfo.InvariantCulture), outcome.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(7u, stored.SignCount);
        Assert.NotNull(stored.LastUsedAt);
        Assert.Equal([owner.Id.Value], kept);
    }

    [Fact]
    public async Task A_passkey_nobody_registered_signs_no_long_account_in()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg, o => o.PublicOrigin = Origin);
        var owner = await ConfirmedAsync(harness);
        using var stranger = new TestAuthenticator();
        using var scope = harness.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<User, UserId>>();

        var asked = accounts.BeginPasskeySignIn(Origin);
        var outcome = await accounts.CompletePasskeySignInAsync(
            stranger.SignIn(RelyingPartyId, Origin, Base64Url.DecodeFromChars(asked!.Challenge), CurrentKey.ToGuid(owner.Id.Value), asked.State),
            Origin,
            client: null,
            Cancel);

        Assert.False(outcome.Result.Succeeded);
        Assert.Null(outcome.Principal);
    }

    private void RequireServer() => Assert.SkipUnless(_leg.Available, _leg.SkipReason);

    private static Guid SessionOf(ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue("sid")!);
}

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerLongAccountServerTests() : LongAccountServerTests<SqlServerLongDb>(new AuthLeg(AuthServer.SqlServer, "rask_e2e_auth_long"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresLongAccountServerTests() : LongAccountServerTests<PostgresLongDb>(new AuthLeg(AuthServer.Postgres, "rask_e2e_auth_long"));
