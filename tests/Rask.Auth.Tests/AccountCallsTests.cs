using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Wire;

namespace Rask.Auth.Tests;

/// <summary>
///     Register, sign in, sign out and the rest of an account's flows are called on the app's user —
///     <c>User.SignIn(email, password)</c> — and each reaches the same flow of the work's <see cref="IAuth" />.
/// </summary>
public sealed class AccountCallsTests
{
    [Fact]
    public async Task Signing_in_on_the_user_reaches_the_auth_of_the_work_in_progress()
    {
        var auth = new RecordingAuth();
        using var services = new ServiceCollection().AddSingleton<IAuth>(auth).BuildServiceProvider();
        using var work = Ambient.Enter(services);

        var result = await TestUser.SignIn("ada@example.com", "secret", remember: true, returnUrl: "/orders");

        Assert.Same(RecordingAuth.Ok, result);
        Assert.Equal(["SignIn ada@example.com secret True /orders"], auth.Calls);
    }

    [Fact]
    public async Task Every_flow_on_the_user_goes_to_the_same_named_flow_on_the_ambient_auth()
    {
        var auth = new RecordingAuth();
        using var services = new ServiceCollection().AddSingleton<IAuth>(auth).BuildServiceProvider();
        using var work = Ambient.Enter(services);

        await TestUser.Register("ada@example.com", "secret");
        await TestUser.SignOut("/bye");
        await TestUser.SignOutOtherDevices();
        await TestUser.SignOutEverywhere();
        await TestUser.SendPasswordReset("ada@example.com");
        await TestUser.ResetPassword("u1", "t1", "new");
        await TestUser.ConfirmEmail("u1", "t2");

        Assert.Equal(
            [
                "Register ada@example.com secret",
                "SignOut /bye",
                "SignOutOtherDevices",
                "SignOutEverywhere ",
                "SendPasswordReset ada@example.com",
                "ResetPassword u1 t1 new",
                "ConfirmEmail u1 t2",
            ],
            auth.Calls);
    }

    [Fact]
    public async Task Registering_with_values_of_the_user_s_own_hands_them_to_the_auth_typed_as_the_user()
    {
        var auth = new RecordingAuth();
        using var services = new ServiceCollection().AddSingleton<IAuth>(auth).BuildServiceProvider();
        using var work = Ambient.Enter(services);

        var result = await TestUser.Register("ada@example.com", "secret", u => u.Rename("Ada"), returnUrl: "/welcome");

        Assert.Same(RecordingAuth.Ok, result);
        Assert.Equal(["Register ada@example.com secret Ada /welcome"], auth.Calls);
    }

    private sealed class RecordingAuth : IAuth
    {
        public static readonly AuthResult Ok = AuthResult.Success;

        public List<string> Calls { get; } = [];

        public Task<AuthResult> Register(string email, string password, string? returnUrl = null, string? firstRunToken = null) =>
            Record($"Register {email} {password}");

        public Task<AuthResult> Register<TUser>(
            string email, string password, Action<TUser> apply, string? returnUrl = null, string? firstRunToken = null)
            where TUser : class
        {
            var user = TestUser.Blank();
            ((Action<TestUser>)(object)apply)(user);
            return Record($"Register {email} {password} {user.DisplayName} {returnUrl}");
        }

        public Task SignOutOtherDevices() => Record("SignOutOtherDevices");

        public Task SignOutEverywhere(string? returnUrl = null) => Record($"SignOutEverywhere {returnUrl}");

        public Task<AuthResult> SignIn(string email, string password, bool remember = false, string? returnUrl = null) =>
            Record($"SignIn {email} {password} {remember} {returnUrl}");

        public Task SignOut(string? returnUrl = null) => Record($"SignOut {returnUrl}");

        public Task<AuthResult> SendPasswordReset(string email) => Record($"SendPasswordReset {email}");

        public Task<AuthResult> ResetPassword(string userId, string token, string password) =>
            Record($"ResetPassword {userId} {token} {password}");

        public Task<AuthResult> ConfirmEmail(string userId, string token) => Record($"ConfirmEmail {userId} {token}");

        private Task<AuthResult> Record(string call)
        {
            Calls.Add(call);
            return Task.FromResult(Ok);
        }
    }
}
