namespace Rask.Testing.Database.Tests;

/// <summary>
///     <c>User.SignIn(name, roles)</c> signs in as a Rask.Auth account; an app whose user is none is told to sign its own
///     principal in instead (the account half is proved in Rask.Auth.Tests, beside an account).
/// </summary>
public sealed class SignInTests
{
    [Fact]
    public void A_user_that_is_no_Rask_Auth_account_is_refused_and_pointed_at_its_own_principal()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Visitor.SignIn("ann@x.io", Role.Admin));

        Assert.Contains("Visitor.SignIn(name)", error.Message, StringComparison.Ordinal);
        Assert.Contains("Current.UsePrincipal(principal)", error.Message, StringComparison.Ordinal);
        Assert.Null(Current.Principal);
    }
}

/// <summary>An app's own user, kept without Rask.Auth: nothing generates an account into it.</summary>
public sealed class Visitor : Aggregate<Guid>, IUser
{
    private Visitor() { }
}
