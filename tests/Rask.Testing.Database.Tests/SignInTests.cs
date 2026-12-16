namespace Rask.Testing.Database.Tests;

/// <summary>
///     <c>User.SignIn(name, roles)</c> signs in as a Rask.Auth account; where no account is named to it, the test is told
///     to sign its own principal in instead (the account half is proved in Rask.Auth.Tests, beside an account).
/// </summary>
public sealed class SignInTests
{
    [Fact]
    public void Without_an_account_to_sign_in_as_it_is_refused_and_pointed_at_the_tests_own_principal()
    {
        var named = TestAccounts.SignIn;
        TestAccounts.SignIn = null;
        try
        {
            var error = Assert.Throws<InvalidOperationException>(() => Visitor.SignIn("ann@x.io", Role.Admin));

            Assert.Contains("Visitor.SignIn(name)", error.Message, StringComparison.Ordinal);
            Assert.Contains("Current.UsePrincipal(principal)", error.Message, StringComparison.Ordinal);
            Assert.Null(Current.Principal);
        }
        finally
        {
            TestAccounts.SignIn = named;
        }
    }
}

/// <summary>
///     This suite's user: the account a test signs in as. Rask.Auth reaches this project through Rask.Server (the
///     UnsetApp fixture), so it is named to the accounts as an app's user is.
/// </summary>
public sealed class Visitor : Rask.Auth.UserAggregate<Guid>;
