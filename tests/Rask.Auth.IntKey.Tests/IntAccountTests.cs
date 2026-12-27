using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;
using Rask.Values;
using Rask.Wire;

namespace Rask.Auth.IntKey.Tests;

/// <summary>
///     An account keyed by an <see cref="int" /> the store numbers — <c>User : Aggregate&lt;int&gt;, IUser,
///     IBelongsTo&lt;Tenant&gt;</c> — through sign-in, its sessions, a password reset, the throttle, an administrator of no
///     tenant, the tenants it is found across, and the bcrypt hashes its old sign-in wrote.
/// </summary>
public sealed class IntAccountTests
{
    private const string Admin = "admin@rask.test";
    private const string Password = "Password1";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_int_account_is_numbered_by_the_store_and_signs_in_as_its_number()
    {
        await using var harness = await OwnedAsync();

        var outcome = await harness.Accounts.ValidateAsync(Admin, Password, client: null, Cancel);

        var stored = await harness.UserAsync(Admin);
        Assert.True(outcome.Result.Succeeded, $"{outcome.Result.Error} {outcome.Result.Message}");
        Assert.True(stored.Id > 0);
        Assert.Equal(stored.Id.ToString(CultureInfo.InvariantCulture), outcome.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.True(stored.IsInRole(Role.Admin));
    }

    [Fact]
    public async Task An_int_account_s_session_keeps_its_number_resumes_and_ends_at_sign_out()
    {
        await using var harness = await OwnedAsync();
        var held = await harness.SignedInAsync(Admin, Password);
        var stored = await harness.UserAsync(Admin);

        var resumed = await harness.Sessions.ResumeAsync(SessionOf(held), Cancel);
        var ended = await harness.Accounts.SignOutEverywhereAsync(held, Cancel);
        var after = await harness.Sessions.ResumeAsync(SessionOf(held), Cancel);

        await using var db = harness.NewContext();
        var column = db.Model.FindEntityType(typeof(Session))!.FindProperty(nameof(Session.UserId))!.GetValueConverter()?.ProviderClrType;
        Assert.Equal(stored.Id.ToString(CultureInfo.InvariantCulture), resumed!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(Admin, resumed!.Identity!.Name);
        Assert.Equal(1, ended);
        Assert.Null(after);
        Assert.Equal(typeof(int), column);
    }

    [Fact]
    public async Task A_password_reset_names_the_int_account_by_its_number_and_ends_its_sessions()
    {
        await using var harness = await OwnedAsync();
        var held = await harness.SignedInAsync(Admin, Password);
        var token = await harness.ResetTokenAsync(Admin);
        var number = held.FindFirstValue(ClaimTypes.NameIdentifier)!;

        var reset = await harness.Accounts.ResetPasswordAsync(number, token, "NewPassword2", Cancel);

        Assert.True(reset.Succeeded, $"{reset.Error} {reset.Message}");
        Assert.Null(await harness.Sessions.ResumeAsync(SessionOf(held), Cancel));
        Assert.True((await harness.Accounts.ValidateAsync(Admin, "NewPassword2", client: null, Cancel)).Result.Succeeded);
        Assert.Equal(AuthError.InvalidCredentials, (await harness.Accounts.ValidateAsync(Admin, Password, client: null, Cancel)).Result.Error);
        Assert.Equal(
            AuthError.InvalidToken,
            (await harness.Accounts.ResetPasswordAsync(Guid.CreateVersion7().ToString(), token, "OtherPassword3", Cancel)).Error);
    }

    [Fact]
    public async Task Too_many_wrong_passwords_hold_the_client_of_an_int_account()
    {
        await using var harness = await OwnedAsync(o => o.SignInAttemptsPerMinute = 3);
        for (var i = 0; i < 3; i++)
        {
            await harness.Accounts.ValidateAsync(Admin, "WrongPassword1", "10.0.0.1", Cancel);
        }

        var held = await harness.Accounts.ValidateAsync(Admin, Password, "10.0.0.1", Cancel);
        var elsewhere = await harness.Accounts.ValidateAsync(Admin, Password, "10.0.0.2", Cancel);

        Assert.Equal(AuthError.TooManyAttempts, held.Result.Error);
        Assert.True(elsewhere.Result.Succeeded, $"{elsewhere.Result.Error} {elsewhere.Result.Message}");
    }

    [Fact]
    public async Task An_administrator_of_no_tenant_signs_in_with_none_and_then_acts_in_the_one_chosen()
    {
        await using var harness = await OwnedAsync();
        var acme = await harness.AddTenantAsync("Acme");
        var held = await harness.SignedInAsync(Admin, Password);
        using var read = harness.BindReadFaces();

        var chosen = await harness.Accounts.ActInTenantAsync(held, CurrentKey.ToGuid(acme), Cancel);
        var acting = await harness.Sessions.RevalidateAsync(SessionOf(held), held, used: true, Cancel);

        Assert.Null((await harness.UserAsync(Admin)).TenantId);
        Assert.Null(held.FindFirstValue(TenantInFlight.ClaimType));
        Assert.True(chosen.Succeeded, $"{chosen.Error} {chosen.Message}");
        Assert.Equal(CurrentKey.ToGuid(acme).ToString(), acting!.FindFirstValue(TenantInFlight.ClaimType));
    }

    [Fact]
    public async Task A_member_is_found_by_name_across_every_tenant_and_signs_in_to_their_own()
    {
        await using var harness = await OwnedAsync();
        await harness.AddTenantAsync("Acme");
        var globex = await harness.AddTenantAsync("Globex");
        await harness.ImportAsync("nagy@rask.test", Hash(Password), globex);

        var outcome = await harness.Accounts.ValidateAsync("nagy@rask.test", Password, client: null, Cancel);

        Assert.True(outcome.Result.Succeeded, $"{outcome.Result.Error} {outcome.Result.Message}");
        Assert.Equal(CurrentKey.ToGuid(globex).ToString(), outcome.Principal!.FindFirstValue(TenantInFlight.ClaimType));
    }

    [Fact]
    public async Task A_name_two_tenants_hold_refuses_sign_in_to_both()
    {
        await using var harness = await OwnedAsync();
        var acme = await harness.AddTenantAsync("Acme");
        var globex = await harness.AddTenantAsync("Globex");
        await harness.ImportAsync("kovacs@rask.test", Hash(Password), acme);
        await harness.ImportAsync("kovacs@rask.test", Hash(Password), globex);

        var outcome = await harness.Accounts.ValidateAsync("kovacs@rask.test", Password, client: null, Cancel);

        Assert.Equal(AuthError.InvalidCredentials, outcome.Result.Error);
        Assert.Null(outcome.Principal);
    }

    [Fact]
    public async Task A_bcrypt_hash_the_old_sign_in_wrote_signs_in_and_is_renewed_to_pbkdf2()
    {
        await using var harness = await OwnedAsync();
        var acme = await harness.AddTenantAsync("Acme");
        var id = await harness.ImportAsync("szabo@rask.test", BCrypt.Net.BCrypt.HashPassword(Password, 10), acme);

        var first = await harness.Accounts.ValidateAsync("szabo@rask.test", Password, client: null, Cancel);
        var renewed = (await harness.UserAsync("szabo@rask.test")).Password.Encoded;
        var again = await harness.Accounts.ValidateAsync("szabo@rask.test", Password, client: null, Cancel);

        Assert.True(first.Result.Succeeded, $"{first.Result.Error} {first.Result.Message}");
        Assert.Equal(id.ToString(CultureInfo.InvariantCulture), first.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.StartsWith("$rask$pbkdf2-sha256$", renewed, StringComparison.Ordinal);
        Assert.True(again.Result.Succeeded);
    }

    [Fact]
    public async Task An_administrator_creates_an_int_account_in_the_tenant_in_flight()
    {
        await using var harness = await OwnedAsync();
        var acme = await harness.AddTenantAsync("Acme");
        var admin = (await harness.UserAsync(Admin)).Id;

        var created = await AsAdminAsync(harness, admin, acme, () => Accounts.Create("kiss@rask.test", Password, Cancel));

        var stored = await harness.UserAsync("kiss@rask.test");
        Assert.True(created.Succeeded, $"{created.Error} {created.Message}");
        Assert.Equal(acme, stored.TenantId);
        Assert.True(stored.Id > admin);
    }

    [Fact]
    public async Task The_signed_in_int_account_is_User_Current_by_its_number()
    {
        await using var harness = await OwnedAsync();
        var held = await harness.SignedInAsync(Admin, Password);
        using var read = harness.BindReadFaces();

        int? current;
        using (Current.UsePrincipal(held))
        {
            current = User.Current?.Id;
        }

        Assert.Equal((await harness.UserAsync(Admin)).Id, current);
    }

    [Fact]
    public async Task In_a_tenant_another_tenant_s_account_is_not_found_by_its_id_and_its_own_is()
    {
        await using var harness = await OwnedAsync();
        var acme = await harness.AddTenantAsync("Acme");
        var globex = await harness.AddTenantAsync("Globex");
        var own = await harness.ImportAsync("kiss@rask.test", Hash(Password), acme);
        var theirs = await harness.ImportAsync("nagy@rask.test", Hash(Password), globex);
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
        await using var harness = await OwnedAsync();
        var acme = await harness.AddTenantAsync("Acme");
        var globex = await harness.AddTenantAsync("Globex");
        var theirs = await harness.ImportAsync("nagy@rask.test", Hash(Password), globex);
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
        await using var harness = await OwnedAsync();
        var acme = await harness.AddTenantAsync("Acme");
        var globex = await harness.AddTenantAsync("Globex");
        await harness.ImportAsync("kiss@rask.test", Hash(Password), acme);
        await harness.ImportAsync("nagy@rask.test", Hash(Password), globex);

        var kiss = await harness.SignedInAsync("kiss@rask.test", Password);
        var nagy = await harness.SignedInAsync("nagy@rask.test", Password);
        var admin = await harness.Accounts.ValidateAsync(Admin, Password, client: null, Cancel);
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
        await using var harness = await OwnedAsync();
        var acme = await harness.AddTenantAsync("Acme");
        var globex = await harness.AddTenantAsync("Globex");
        await harness.ImportAsync("kiss@rask.test", Hash(Password), acme);
        await harness.ImportAsync("nagy@rask.test", Hash(Password), globex);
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
        await using var harness = await OwnedAsync();
        var acme = await harness.AddTenantAsync("Acme");
        var globex = await harness.AddTenantAsync("Globex");
        var own = await harness.ImportAsync("kiss@rask.test", Hash(Password), acme);
        var theirs = await harness.ImportAsync("nagy@rask.test", Hash(Password), globex);
        var admin = (await harness.UserAsync(Admin)).Id;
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

    // The first account registered, with the first-run token: the administrator, of no tenant.
    private static async Task<IntHarness> OwnedAsync(Action<AuthOptions>? configure = null)
    {
        var harness = new IntHarness(configure);
        await harness.StartAsync();
        var registered = await harness.Accounts.RegisterAsync(Admin, Password, IntHarness.FirstRunToken, client: null, Cancel);
        Assert.True(registered.Result.Succeeded, $"{registered.Result.Error} {registered.Result.Message}");

        return harness;
    }

    // The administrator at work in a tenant, as a page of theirs is.
    private static async Task<T> AsAdminAsync<T>(IntHarness harness, int admin, int tenant, Func<Task<T>> act)
    {
        await using var scope = harness.Services.CreateAsyncScope();
        using (Db.UseScope(scope.ServiceProvider))
        using (Current.UseUser(admin))
        using (Tenant.Use(tenant))
        {
            return await act();
        }
    }

    private static string Hash(string password) => new PasswordHasher(iterations: 1_000).Hash(password);

    [Fact]
    public async Task During_the_overlap_a_session_or_passkey_the_old_release_soft_deleted_is_refused_and_after_the_drop_all_is_as_it_was()
    {
        await using var harness = await OwnedAsync();
        var ended = await harness.SignedInAsync(Admin, Password);
        var stored = await harness.UserAsync(Admin);
        var passkey = Passkey.Register(CurrentKey.ToGuid(stored.Id), "Laptop", [1, 2, 3], [4, 5, 6], -7, 0, backedUp: false, transports: null, Moment.Now);
        await using (var db = harness.NewContext())
        {
            db.Add(passkey);
            await db.SaveChangesAsync(Cancel);
            await OldRelease(db, "ALTER TABLE {0} ADD COLUMN \"DeletedAt\" TEXT NULL");
            await OldRelease(db, "UPDATE {0} SET \"DeletedAt\" = '2026-12-27 10:00:00'");
        }

        var refused = await harness.Sessions.ResumeAsync(SessionOf(ended), Cancel);
        var live = await harness.SignedInAsync(Admin, Password);
        var resumed = await harness.Sessions.ResumeAsync(SessionOf(live), Cancel);
        bool removed;
        await using (var db = harness.NewContext())
        {
            removed = await OverlapSoftDelete.IsStampedAsync<Passkey>(db, passkey.Id, Cancel);
            await OldRelease(db, "ALTER TABLE {0} DROP COLUMN \"DeletedAt\"");
        }
        var afterDrop = await harness.Sessions.ResumeAsync(SessionOf(live), Cancel);
        await using var read = harness.NewContext();
        var passkeyAfterDrop = await OverlapSoftDelete.IsStampedAsync<Passkey>(read, passkey.Id, Cancel);

        Assert.Null(refused);
        Assert.NotNull(resumed);
        Assert.True(removed);
        Assert.NotNull(afterDrop);
        Assert.False(passkeyAfterDrop);
    }

    // The statement run on both of Rask.Auth's tables, as the release before the retirement of their soft delete left them.
    private static async Task OldRelease(DbContext db, string statement)
    {
        foreach (var entity in new[] { typeof(Session), typeof(Passkey) })
        {
            var table = "\"" + db.Model.FindEntityType(entity)!.GetTableName() + "\"";

            // Identifiers of the model, not a value of anybody's.
#pragma warning disable EF1002, EF1003
            await db.Database.ExecuteSqlRawAsync(string.Format(CultureInfo.InvariantCulture, statement, table), Cancel);
#pragma warning restore EF1002, EF1003
        }
    }

    private static Guid SessionOf(ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue("sid")!);
}
