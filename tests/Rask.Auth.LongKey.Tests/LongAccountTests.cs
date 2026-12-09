using System.Globalization;
using System.Security.Claims;
using Rask.Data;
using Rask.Wire;

namespace Rask.Auth.LongKey.Tests;

/// <summary>
///     An account keyed by a typed id over a <see cref="long" /> the store numbers — <c>User : Aggregate&lt;UserId&gt;, IUser</c>
///     with <c>UserId(long Value)</c> — through sign-in, its sessions, a password reset and the throttle.
/// </summary>
public sealed class LongAccountTests
{
    private const string Admin = "admin@rask.test";
    private const string Password = "Password1";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_long_account_is_numbered_by_the_store_and_signs_in_as_its_number()
    {
        await using var harness = await OwnedAsync();

        var outcome = await harness.Accounts.ValidateAsync(Admin, Password, client: null, Cancel);

        var stored = await harness.UserAsync(Admin);
        Assert.True(outcome.Result.Succeeded, $"{outcome.Result.Error} {outcome.Result.Message}");
        Assert.True(stored.Id.Value > 0);
        Assert.Equal(stored.Id.Value.ToString(CultureInfo.InvariantCulture), outcome.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(CurrentKey.ToGuid(stored.Id.Value), AuthPrincipal.UserId(outcome.Principal));
    }

    [Fact]
    public async Task A_long_account_s_session_keeps_its_number_resumes_and_ends_at_sign_out()
    {
        await using var harness = await OwnedAsync();
        var held = await harness.SignedInAsync(Admin, Password);
        var stored = await harness.UserAsync(Admin);

        var resumed = await harness.Sessions.ResumeAsync(SessionOf(held), Cancel);
        await harness.Sessions.EndAsync(SessionOf(held), Cancel);
        var after = await harness.Sessions.ResumeAsync(SessionOf(held), Cancel);

        await using var db = harness.NewContext();
        var column = db.Model.FindEntityType(typeof(Session))!.FindProperty(nameof(Session.UserId))!.GetValueConverter()?.ProviderClrType;
        Assert.Equal(stored.Id.Value.ToString(CultureInfo.InvariantCulture), resumed!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(Admin, resumed!.Identity!.Name);
        Assert.Null(after);
        Assert.Equal(typeof(long), column);
    }

    [Fact]
    public async Task A_password_reset_names_the_long_account_by_its_number_and_ends_its_sessions()
    {
        await using var harness = await OwnedAsync();
        var held = await harness.SignedInAsync(Admin, Password);
        var token = await harness.ResetTokenAsync(Admin);
        var number = held.FindFirstValue(ClaimTypes.NameIdentifier)!;

        var reset = await harness.Accounts.ResetPasswordAsync(number, token, "NewPassword2", Cancel);

        Assert.True(reset.Succeeded, $"{reset.Error} {reset.Message}");
        Assert.Null(await harness.Sessions.ResumeAsync(SessionOf(held), Cancel));
        Assert.True((await harness.Accounts.ValidateAsync(Admin, "NewPassword2", client: null, Cancel)).Result.Succeeded);
        Assert.Equal(AuthError.InvalidToken, (await harness.Accounts.ResetPasswordAsync("not-a-number", token, "OtherPassword3", Cancel)).Error);
    }

    [Fact]
    public async Task Too_many_wrong_passwords_hold_the_client_of_a_long_account()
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
    public async Task A_second_registration_is_numbered_after_the_first_and_signs_in_as_its_number()
    {
        await using var harness = await OwnedAsync();

        var second = await harness.Accounts.RegisterAsync("second@rask.test", Password, firstRunToken: null, client: null, Cancel);

        var first = await harness.UserAsync(Admin);
        var stored = await harness.UserAsync("second@rask.test");
        Assert.True(second.Result.Succeeded, $"{second.Result.Error} {second.Result.Message}");
        Assert.True(stored.Id.Value > first.Id.Value);
        Assert.Equal(stored.Id.Value.ToString(CultureInfo.InvariantCulture), second.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
    }

    // The first account registered, with the first-run token: the administrator.
    private static async Task<LongHarness> OwnedAsync(Action<AuthOptions>? configure = null)
    {
        var harness = new LongHarness(configure);
        await harness.StartAsync();
        var registered = await harness.Accounts.RegisterAsync(Admin, Password, LongHarness.FirstRunToken, client: null, Cancel);
        Assert.True(registered.Result.Succeeded, $"{registered.Result.Error} {registered.Result.Message}");

        return harness;
    }

    private static Guid SessionOf(ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue("sid")!);
}
