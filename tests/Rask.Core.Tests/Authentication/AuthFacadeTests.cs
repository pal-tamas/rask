using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Wire;

namespace Rask.Core.Tests.Authentication;

/// <summary>
///     <c>Auth</c> is the sign-in of an app that keeps no accounts; an app with accounts signs in and out on its user, whose
///     generated calls reach the work's <see cref="IAuth" /> through <see cref="AccountsInFlight" />.
/// </summary>
public class AuthFacadeTests
{
    [Fact]
    public void The_account_calls_reach_the_auth_of_the_work_in_progress()
    {
        var auth = new NoAuth();
        using var services = new ServiceCollection().AddSingleton<IAuth>(auth).BuildServiceProvider();
        using var work = Ambient.Enter(services);

        Assert.Same(auth, AccountsInFlight.Auth);
    }

    [Fact]
    public void An_account_call_outside_any_work_in_progress_says_to_inject_IAuth_instead()
    {
        using var none = Ambient.Enter((IServiceProvider?)null);

        var error = Assert.Throws<InvalidOperationException>(() => AccountsInFlight.Auth);

        Assert.Contains("outside any work in progress", error.Message, StringComparison.Ordinal);
        Assert.Contains("Inject IAuth", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Signing_out_without_accounts_ends_the_session_alone()
    {
        var said = new List<string>();
        using var services = new ServiceCollection().AddSingleton<IAuthSignIn>(new RecordingSignIn(said)).BuildServiceProvider();
        using var work = Ambient.Enter(services);

        await Auth.SignOut("/bye");

        Assert.Equal(["sign out to /bye"], said);
    }

    [Fact]
    public async Task Signing_out_through_Auth_in_an_app_with_accounts_says_to_sign_out_on_the_user()
    {
        var said = new List<string>();
        using var services = new ServiceCollection()
            .AddSingleton<IAuth>(new NoAuth())
            .AddSingleton<IAuthSignIn>(new RecordingSignIn(said))
            .BuildServiceProvider();
        using var work = Ambient.Enter(services);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Auth.SignOut());
        var choosing = await Assert.ThrowsAsync<InvalidOperationException>(() => Auth.ActInTenant(Guid.NewGuid()));

        Assert.Contains("User.SignOut()", error.Message, StringComparison.Ordinal);
        Assert.Contains("User.ActInTenant(tenant)", choosing.Message, StringComparison.Ordinal);
        Assert.Empty(said);
    }

    private sealed class RecordingSignIn(List<string> said) : IAuthSignIn
    {
        public Task SignIn(ClaimsPrincipal principal, string? returnUrl = null, string? scheme = null, bool persistent = false) =>
            Task.CompletedTask;

        public Task SignInWithToken(string token, string? returnUrl = null) => Task.CompletedTask;

        public Task SignOut(string? returnUrl = null, string? scheme = null)
        {
            said.Add($"sign out to {returnUrl}");
            return Task.CompletedTask;
        }
    }

    private sealed class NoAuth : IAuth
    {
        public Task<AuthResult> Register(string email, string password, string? returnUrl = null, string? firstRunToken = null) =>
            throw new NotSupportedException();

        public Task SignOutOtherDevices() => throw new NotSupportedException();

        public Task SignOutEverywhere(string? returnUrl = null) => throw new NotSupportedException();

        public Task<AuthResult> SignIn(string email, string password, bool remember = false, string? returnUrl = null) =>
            throw new NotSupportedException();

        public Task SignOut(string? returnUrl = null) => throw new NotSupportedException();

        public Task<AuthResult> SendPasswordReset(string email) => throw new NotSupportedException();

        public Task<AuthResult> ResetPassword(string userId, string token, string password) => throw new NotSupportedException();

        public Task<AuthResult> ConfirmEmail(string userId, string token) => throw new NotSupportedException();
    }
}
