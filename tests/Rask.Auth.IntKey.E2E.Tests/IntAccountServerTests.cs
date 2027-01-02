using System.Buffers.Text;
using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Auth.IntKey.Tests;
using Rask.Auth.ProviderTests;
using Rask.Auth.Tests;
using Rask.Data;
using Rask.Providers.E2E.Tests;
using Rask.Values;
using Rask.Wire;
using static Rask.Auth.IntKey.E2E.Tests.IntServer;

namespace Rask.Auth.IntKey.E2E.Tests;

/// <summary>
///     An account keyed by an <see cref="int" /> the database numbers — <c>User : Aggregate&lt;int&gt;, IUser,
///     IBelongsTo&lt;Tenant&gt;</c> — on a real SQL Server and a real PostgreSQL: its identity numbering, sign-in, its
///     sessions and passkeys in columns of the key's own type, a reset, the throttle, an administrator of no tenant, the
///     name found across tenants, and the last number an int holds.
/// </summary>
public abstract class IntAccountServerTests<TDb>
    where TDb : IntDb
{
    private readonly AuthLeg _leg;

    private protected IntAccountServerTests(AuthLeg leg) => _leg = leg;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_int_account_is_numbered_by_the_identity_and_signs_in_as_its_number()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var acme = await AddTenantAsync(harness, "Acme");
        var second = await ImportAsync(harness, "second@rask.test", Hash(AdminPassword), acme);

        var first = await harness.Accounts.ValidateAsync(AdminEmail, AdminPassword, client: null, Cancel);
        var next = await harness.Accounts.ValidateAsync("second@rask.test", AdminPassword, client: null, Cancel);

        var stored = await UserAsync(harness, AdminEmail);
        Assert.True(first.Result.Succeeded, $"{first.Result.Error} {first.Result.Message}");
        Assert.True(next.Result.Succeeded, $"{next.Result.Error} {next.Result.Message}");
        Assert.True(stored.Id >= 1);
        Assert.True(second > stored.Id);
        Assert.Equal(stored.Id.ToString(CultureInfo.InvariantCulture), first.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(second.ToString(CultureInfo.InvariantCulture), next.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.True(stored.IsInRole(Role.Admin));
    }

    [Fact]
    public async Task An_int_account_s_session_resumes_ends_at_sign_out_and_is_kept_in_a_column_of_an_int()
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
        var kept = await _leg.NumbersAsync(db, typeof(Session), nameof(Session.UserId));
        Assert.Equal(stored.Id.ToString(CultureInfo.InvariantCulture), resumed!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(AdminEmail, resumed!.Identity!.Name);
        Assert.Equal(1, ended);
        Assert.Null(after);
        Assert.True(sessionColumn is "int" or "integer", sessionColumn);
        Assert.True(passkeyColumn is "int" or "integer", passkeyColumn);
        Assert.Equal([stored.Id], kept);
    }

    [Fact]
    public async Task A_password_reset_names_the_int_account_by_its_number_and_ends_its_sessions()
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
        Assert.Equal(AuthError.InvalidCredentials, (await harness.Accounts.ValidateAsync(AdminEmail, AdminPassword, client: null, Cancel)).Result.Error);
        Assert.Equal(
            AuthError.InvalidToken,
            (await harness.Accounts.ResetPasswordAsync(Guid.CreateVersion7().ToString(), token, "OtherPassword3", Cancel)).Error);
    }

    [Fact]
    public async Task Too_many_wrong_passwords_hold_the_client_of_an_int_account()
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
    public async Task An_administrator_of_no_tenant_is_stored_with_a_null_tenant_and_signs_in_with_none()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        await AddTenantAsync(harness, "Acme");

        var held = await harness.SignedInAsync(AdminEmail, AdminPassword);

        var stored = await UserAsync(harness, AdminEmail);
        Assert.Null(stored.TenantId);
        Assert.Null(held.FindFirstValue(TenantInFlight.ClaimType));
        Assert.True(stored.IsInRole(Role.Admin));
    }

    [Fact]
    public async Task A_member_is_found_by_name_across_every_tenant_and_signs_in_to_their_own()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        await AddTenantAsync(harness, "Acme");
        var globex = await AddTenantAsync(harness, "Globex");
        await ImportAsync(harness, "nagy@rask.test", Hash(AdminPassword), globex);

        var outcome = await harness.Accounts.ValidateAsync("nagy@rask.test", AdminPassword, client: null, Cancel);

        Assert.True(outcome.Result.Succeeded, $"{outcome.Result.Error} {outcome.Result.Message}");
        Assert.Equal(CurrentKey.ToGuid(globex).ToString(), outcome.Principal!.FindFirstValue(TenantInFlight.ClaimType));
    }

    [Fact]
    public async Task A_name_two_tenants_hold_refuses_sign_in_to_both()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var acme = await AddTenantAsync(harness, "Acme");
        var globex = await AddTenantAsync(harness, "Globex");
        await ImportAsync(harness, "kovacs@rask.test", Hash(AdminPassword), acme);
        await ImportAsync(harness, "kovacs@rask.test", Hash(AdminPassword), globex);

        var outcome = await harness.Accounts.ValidateAsync("kovacs@rask.test", AdminPassword, client: null, Cancel);

        Assert.Equal(AuthError.InvalidCredentials, outcome.Result.Error);
        Assert.Null(outcome.Principal);
    }

    [Fact]
    public async Task A_name_twice_in_one_tenant_is_refused_by_the_unique_index_and_the_first_stays()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var acme = await AddTenantAsync(harness, "Acme");
        await ImportAsync(harness, "szabo@rask.test", Hash(AdminPassword), acme);

        var refused = await Record.ExceptionAsync(() => ImportAsync(harness, "szabo@rask.test", Hash(AdminPassword), acme));

        using var across = TenantInFlight.Across();
        await using var db = harness.NewContext();
        var rows = await db.Set<User>().CountAsync(u => u.Email == "szabo@rask.test", Cancel);
        Assert.NotNull(refused);
        Assert.Equal(1, rows);
    }

    [Fact]
    public async Task The_last_number_an_int_holds_is_an_account_that_signs_in_has_a_session_and_a_passkey()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var acme = await AddTenantAsync(harness, "Acme");
        await using (var reseed = harness.NewContext())
        {
            await _leg.ReseedAsync(reseed, typeof(User), int.MaxValue - 1);
        }

        var last = await ImportAsync(harness, "last@rask.test", Hash(AdminPassword), acme);
        var outcome = await harness.Accounts.ValidateAsync("last@rask.test", AdminPassword, client: null, Cancel);
        var held = await harness.SignedInAsync("last@rask.test", AdminPassword);
        var resumed = await harness.Sessions.ResumeAsync(SessionOf(held), Cancel);
        await using var db = harness.NewContext();
        db.Add(Passkey.Register(CurrentKey.ToGuid(last), "Laptop", [1, 2, 3], [4, 5, 6], -7, 0, backedUp: false, null, Moment.Now));
        await db.SaveChangesAsync(Cancel);

        var sessions = await _leg.NumbersAsync(db, typeof(Session), nameof(Session.UserId));
        var passkeys = await _leg.NumbersAsync(db, typeof(Passkey), nameof(Passkey.UserId));
        Assert.Equal(int.MaxValue, last);
        Assert.True(outcome.Result.Succeeded, $"{outcome.Result.Error} {outcome.Result.Message}");
        Assert.Equal("2147483647", outcome.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("2147483647", resumed!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal([int.MaxValue], sessions);
        Assert.Equal([int.MaxValue], passkeys);
    }

    [Fact]
    public async Task A_passkey_is_added_to_the_int_account_and_signs_it_in_with_its_counter_kept()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg, o => o.PublicOrigin = Origin);
        var owner = await ConfirmedAsync(harness);
        var userId = CurrentKey.ToGuid(owner.Id);
        using var authenticator = new TestAuthenticator();
        using var scope = harness.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<User, int>>();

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
        Assert.Equal(owner.Id.ToString(CultureInfo.InvariantCulture), outcome.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(7u, stored.SignCount);
        Assert.NotNull(stored.LastUsedAt);
        Assert.Equal([owner.Id], kept);
    }

    [Fact]
    public async Task A_passkey_nobody_registered_signs_no_int_account_in()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg, o => o.PublicOrigin = Origin);
        var owner = await ConfirmedAsync(harness);
        using var stranger = new TestAuthenticator();
        using var scope = harness.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<User, int>>();

        var asked = accounts.BeginPasskeySignIn(Origin);
        var outcome = await accounts.CompletePasskeySignInAsync(
            stranger.SignIn(RelyingPartyId, Origin, Base64Url.DecodeFromChars(asked!.Challenge), CurrentKey.ToGuid(owner.Id), asked.State),
            Origin,
            client: null,
            Cancel);

        Assert.False(outcome.Result.Succeeded);
        Assert.Null(outcome.Principal);
    }

    [Fact]
    public async Task An_administrator_of_no_tenant_acts_in_the_tenant_chosen_through_the_read_faces()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var acme = await AddTenantAsync(harness, "Acme");
        var held = await harness.SignedInAsync(AdminEmail, AdminPassword);
        using var read = harness.BindReadFaces();

        var chosen = await harness.Accounts.ActInTenantAsync(held, CurrentKey.ToGuid(acme), Cancel);
        var acting = await harness.Sessions.RevalidateAsync(SessionOf(held), held, used: true, Cancel);

        Assert.True(chosen.Succeeded, $"{chosen.Error} {chosen.Message}");
        Assert.Equal(CurrentKey.ToGuid(acme).ToString(), acting!.FindFirstValue(TenantInFlight.ClaimType));
    }

    [Fact]
    public async Task In_a_tenant_another_tenant_s_account_is_not_found_by_its_id_and_its_own_is()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var acme = await AddTenantAsync(harness, "Acme");
        var globex = await AddTenantAsync(harness, "Globex");
        var own = await ImportAsync(harness, "kiss@rask.test", Hash(AdminPassword), acme);
        var theirs = await ImportAsync(harness, "nagy@rask.test", Hash(AdminPassword), globex);
        using var read = harness.BindReadFaces();

        User? found;
        User? foreign;
        Exception? find;
        Exception? load;
        using (Tenant.Use(acme))
        {
            found = await GeneratedModelWrites.FindOrDefault<User>(own, Cancel);
            foreign = await GeneratedModelWrites.FindOrDefault<User>(theirs, Cancel);
            find = await Record.ExceptionAsync(() => GeneratedModelWrites.Find<User>(theirs, Cancel));
            load = await Record.ExceptionAsync(() => GeneratedModelWrites.Load<User>(theirs, cancellationToken: Cancel));
        }

        Assert.Equal(own, found?.Id);
        Assert.Null(foreign);
        Assert.IsAssignableFrom<NotFound>(find);
        Assert.IsAssignableFrom<NotFound>(load);
    }

    [Fact]
    public async Task An_edit_form_opened_on_another_tenant_s_account_finds_nothing_to_fill_from()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var acme = await AddTenantAsync(harness, "Acme");
        var globex = await AddTenantAsync(harness, "Globex");
        var theirs = await ImportAsync(harness, "nagy@rask.test", Hash(AdminPassword), globex);
        using var read = harness.BindReadFaces();

        // What a generated edit form's OnMount fills from (its `UpdateLoad(id)`): null is the form's NotFound.
        User? inAcme;
        User? inGlobex;
        using (Tenant.Use(acme))
        {
            inAcme = await GeneratedModelWrites.FindOrDefault<User>(theirs, Cancel);
        }

        using (Tenant.Use(globex))
        {
            inGlobex = await GeneratedModelWrites.FindOrDefault<User>(theirs, Cancel);
        }

        Assert.Null(inAcme);
        Assert.Equal(theirs, inGlobex?.Id);
    }

    [Fact]
    public async Task Sign_in_still_finds_each_tenant_s_user_and_resumes_their_session_in_their_tenant()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var acme = await AddTenantAsync(harness, "Acme");
        var globex = await AddTenantAsync(harness, "Globex");
        await ImportAsync(harness, "kiss@rask.test", Hash(AdminPassword), acme);
        await ImportAsync(harness, "nagy@rask.test", Hash(AdminPassword), globex);

        var kiss = await harness.SignedInAsync("kiss@rask.test", AdminPassword);
        var nagy = await harness.SignedInAsync("nagy@rask.test", AdminPassword);
        var admin = await harness.Accounts.ValidateAsync(AdminEmail, AdminPassword, client: null, Cancel);
        ClaimsPrincipal? resumed;
        using (Tenant.Use(acme))
        {
            resumed = await harness.Sessions.ResumeAsync(SessionOf(nagy), Cancel);
        }

        Assert.Equal(CurrentKey.ToGuid(acme).ToString(), kiss.FindFirstValue(TenantInFlight.ClaimType));
        Assert.Equal(CurrentKey.ToGuid(globex).ToString(), nagy.FindFirstValue(TenantInFlight.ClaimType));
        Assert.True(admin.Result.Succeeded, $"{admin.Result.Error} {admin.Result.Message}");
        Assert.Equal(CurrentKey.ToGuid(globex).ToString(), resumed!.FindFirstValue(TenantInFlight.ClaimType));
    }

    [Fact]
    public async Task The_read_guard_stops_an_account_read_whose_filter_names_another_tenant()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var acme = await AddTenantAsync(harness, "Acme");
        var globex = await AddTenantAsync(harness, "Globex");
        await ImportAsync(harness, "kiss@rask.test", Hash(AdminPassword), acme);
        await ImportAsync(harness, "nagy@rask.test", Hash(AdminPassword), globex);
        await using var db = harness.NewContext();

        TenantLeakBlocked queried;
        TenantLeakBlocked materialized;
        using (Tenant.Use(acme))
        using (IntDb.FilterAs(CurrentKey.ToGuid(globex)))
        {
            queried = await Assert.ThrowsAsync<TenantLeakBlocked>(() => db.Set<User>().AsNoTracking().ToListAsync(Cancel));

            // Acme named by a parameter of its own, so the SQL passes and Globex's row is stopped as it is materialized.
            materialized = await Assert.ThrowsAsync<TenantLeakBlocked>(() =>
                db.Set<User>().AsNoTracking().Where(u => u.TenantId != acme).ToListAsync(Cancel));
        }

        Assert.Equal(CurrentKey.ToGuid(acme), queried.Expected);
        Assert.Equal(CurrentKey.ToGuid(acme), materialized.Expected);
        Assert.Equal(CurrentKey.ToGuid(globex), materialized.Found);
    }

    [Fact]
    public async Task A_tenant_s_row_names_its_own_user_or_an_administrator_and_never_another_tenant_s_user()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var acme = await AddTenantAsync(harness, "Acme");
        var globex = await AddTenantAsync(harness, "Globex");
        var own = await ImportAsync(harness, "kiss@rask.test", Hash(AdminPassword), acme);
        var theirs = await ImportAsync(harness, "nagy@rask.test", Hash(AdminPassword), globex);
        var admin = (await UserAsync(harness, AdminEmail)).Id;
        await using var db = harness.NewContext();

        UnprocessableContent added;
        UnprocessableContent changed;
        using (Tenant.Use(acme))
        {
            var mine = Memo.By(own, "own");
            db.Add(mine);
            db.Add(Memo.By(admin, "the administrator's"));
            await db.SaveChangesAsync(Cancel);

            db.Add(Memo.By(theirs, "theirs"));
            added = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => db.SaveChangesAsync(Cancel));
            db.ChangeTracker.Clear();

            var stored = await db.Set<Memo>().SingleAsync(m => m.Id == mine.Id, Cancel);
            stored.SignedBy(theirs);
            changed = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => db.SaveChangesAsync(Cancel));
        }

        Assert.Equal(["Author"], Assert.Single(added.Failures).Fields);
        Assert.Equal(["Author"], Assert.Single(changed.Failures).Fields);
        using (TenantInFlight.Across())
        {
            await using var read = harness.NewContext();
            Assert.Equal(["own", "the administrator's"], await read.Set<Memo>().OrderBy(m => m.Text).Select(m => m.Text).ToListAsync(Cancel));
        }
    }

    [Fact]
    public async Task During_the_overlap_a_session_the_old_release_soft_deleted_is_refused_and_after_the_drop_sessions_still_resume()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var ended = await harness.SignedInAsync(AdminEmail, AdminPassword);
        await using (var db = harness.NewContext())
        {
            await _leg.AddDeletedAtAsync(db, typeof(Session));
            await _leg.StampDeletedAtAsync(db, typeof(Session));
        }

        var refused = await harness.Sessions.ResumeAsync(SessionOf(ended), Cancel);
        var live = await harness.SignedInAsync(AdminEmail, AdminPassword);
        var resumed = await harness.Sessions.ResumeAsync(SessionOf(live), Cancel);
        await using (var db = harness.NewContext())
        {
            await _leg.DropDeletedAtAsync(db, typeof(Session));
        }
        var afterDrop = await harness.Sessions.ResumeAsync(SessionOf(live), Cancel);

        Assert.Null(refused);
        Assert.NotNull(resumed);
        Assert.NotNull(afterDrop);
    }

    [Fact]
    public async Task During_the_overlap_a_passkey_the_old_release_soft_deleted_counts_as_removed_and_after_the_drop_as_it_is()
    {
        RequireServer();
        await using var harness = await OwnedAsync<TDb>(_leg);
        var stored = await UserAsync(harness, AdminEmail);
        var passkey = Passkey.Register(CurrentKey.ToGuid(stored.Id), "Laptop", [1, 2, 3], [4, 5, 6], -7, 0, backedUp: false, transports: null, Moment.Now);
        await using (var db = harness.NewContext())
        {
            db.Add(passkey);
            await db.SaveChangesAsync(Cancel);
        }
        await using var read = harness.NewContext();

        var before = await OverlapSoftDelete.IsStampedAsync<Passkey>(read, passkey.Id, Cancel);
        await _leg.AddDeletedAtAsync(read, typeof(Passkey));
        var unstamped = await OverlapSoftDelete.IsStampedAsync<Passkey>(read, passkey.Id, Cancel);
        await _leg.StampDeletedAtAsync(read, typeof(Passkey));
        var stamped = await OverlapSoftDelete.IsStampedAsync<Passkey>(read, passkey.Id, Cancel);
        await _leg.DropDeletedAtAsync(read, typeof(Passkey));
        var dropped = await OverlapSoftDelete.IsStampedAsync<Passkey>(read, passkey.Id, Cancel);

        Assert.False(before);
        Assert.False(unstamped);
        Assert.True(stamped);
        Assert.False(dropped);
    }

    private void RequireServer() => Assert.SkipUnless(_leg.Available, _leg.SkipReason);

    private static Guid SessionOf(ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue("sid")!);
}

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerIntAccountServerTests() : IntAccountServerTests<SqlServerIntDb>(new AuthLeg(AuthServer.SqlServer, "rask_e2e_auth_int"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresIntAccountServerTests() : IntAccountServerTests<PostgresIntDb>(new AuthLeg(AuthServer.Postgres, "rask_e2e_auth_int"));
