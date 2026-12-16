namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     Finding the app's user — the aggregate that derives from Rask.Auth's <c>UserAggregate&lt;TKey&gt;</c> — and naming it
///     to the accounts. The account is the base class's, so nothing is generated into the user.
/// </summary>
public class AuthUserGeneratorTests
{
    private static readonly string[] References = ["Rask.Wire", "Rask.Data", "Rask.Cqrs", "Rask.Core", "Rask.Auth", "Microsoft.EntityFrameworkCore"];

    private static GeneratorRun Run(string source) => GeneratorHarness.Run(source, new AuthUserGenerator(), References);

    [Fact]
    public void The_one_user_is_named_to_the_accounts()
    {
        const string source = """
            namespace Shop
            {
                public sealed class User : Rask.Auth.UserAggregate<System.Guid>
                {
                    public string DisplayName { get; private set; } = "";
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "global::Rask.Auth.AuthUser.Use<global::Shop.User, global::System.Guid>();",
            run.GeneratedSource("__RaskAuthUser"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_user_that_is_not_partial_gets_nothing_generated_into_it_and_has_the_whole_account()
    {
        const string source = """
            namespace Shop
            {
                public sealed class User : Rask.Auth.UserAggregate<System.Guid>
                {
                    public string DisplayName { get; private set; } = "";

                    public void Rename(string name) => DisplayName = name;
                }

                public static class Uses
                {
                    public static bool Reads(User user)
                    {
                        user.GrantRole(Rask.Role.Admin);
                        user.RevokeRole(new Rask.Role("billing"));
                        return user.IsInRole(Rask.Role.Admin) && user.Email.Length > 0 && user.IsEmailConfirmed &&
                               user.Roles.Count > 0 && user.PasswordChangedAt is null;
                    }

                    public static System.Threading.Tasks.Task<Rask.Wire.AuthResult> Registers() =>
                        User.Register("ann@rask.test", "correct horse", u => u.Rename("Ann"));

                    public static System.Threading.Tasks.Task<Rask.Wire.AuthResult> SignsIn() => User.SignIn("ann@rask.test", "correct horse");
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.False(run.HasGeneratedSource("User.Account"));
        Assert.True(run.HasGeneratedSource("__RaskAuthUser"));
    }

    [Fact]
    public void A_user_s_own_claims_and_delete_override_the_base_s()
    {
        const string source = """
            using System.Collections.Generic;
            using System.Security.Claims;
            namespace Shop
            {
                public sealed class User : Rask.Auth.UserAggregate<System.Guid>
                {
                    public string Plan { get; private set; } = "free";

                    public bool Closed { get; private set; }

                    protected override IEnumerable<Claim> Claims() => [new("plan", Plan)];

                    public override void Delete()
                    {
                        Closed = true;
                        base.Delete();
                    }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.True(run.HasGeneratedSource("__RaskAuthUser"));
    }

    [Fact]
    public void A_user_keyed_by_text_is_named_with_its_key()
    {
        const string source = """
            namespace Shop
            {
                public readonly record struct Username(string Value);

                public sealed class User : Rask.Auth.UserAggregate<string>
                {
                    [Rask.Auth.SignInName] public Username Username { get; private set; }
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Rask.Auth.AuthUser.Use<global::Shop.User, string>();", run.GeneratedSource("__RaskAuthUser"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_user_keyed_by_a_typed_id_over_a_guid_is_named_with_the_way_across_to_the_guid()
    {
        const string source = """
            namespace Shop
            {
                public readonly partial record struct UserId(System.Guid Value);

                public sealed class User : Rask.Auth.UserAggregate<UserId>
                {
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.Diagnostics);
        Assert.Contains(
            "global::Rask.Auth.AuthUser.Use<global::Shop.User, global::Shop.UserId>(static value => new global::Shop.UserId(value), static id => id.Value);",
            run.GeneratedSource("__RaskAuthUser"),
            StringComparison.Ordinal);
    }

    // A user keyed by a number — a users table older than Rask — is an account too: the store numbers it, and a typed id
    // over a number is named with the overload of its value.
    [Theory]
    [InlineData("int", "", "global::Rask.Auth.AuthUser.Use<global::Shop.User, int>();")]
    [InlineData("long", "", "global::Rask.Auth.AuthUser.Use<global::Shop.User, long>();")]
    [InlineData(
        "UserId",
        "public readonly partial record struct UserId(int Value);",
        "global::Rask.Auth.AuthUser.Use<global::Shop.User, global::Shop.UserId>(static (int value) => new global::Shop.UserId(value), static id => id.Value);")]
    [InlineData(
        "UserId",
        "public readonly partial record struct UserId(long Value);",
        "global::Rask.Auth.AuthUser.Use<global::Shop.User, global::Shop.UserId>(static (long value) => new global::Shop.UserId(value), static id => id.Value);")]
    public void A_user_keyed_by_a_number_is_an_account_named_with_its_number(string key, string declaration, string binding)
    {
        var source = $$"""
            namespace Shop
            {
                {{declaration}}

                public sealed class User : Rask.Auth.UserAggregate<{{key}}> { }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(binding, run.GeneratedSource("__RaskAuthUser"), StringComparison.Ordinal);
    }

    [Fact]
    public void Two_user_types_are_RASK074_and_wire_nothing()
    {
        const string source = """
            namespace Shop
            {
                public sealed class User : Rask.Auth.UserAggregate<System.Guid> { }
                public sealed class Admin : Rask.Auth.UserAggregate<System.Guid> { }
            }
            """;

        var run = Run(source);

        Assert.Contains(run.Diagnostics, d => d.Id == "RASK074");
        Assert.False(run.HasGeneratedSource("__RaskAuthUser"));
    }

    [Fact]
    public void An_aggregate_that_does_not_derive_from_UserAggregate_is_not_a_user()
    {
        const string source = """
            namespace Shop
            {
                public sealed class Customer : Rask.Data.Aggregate<System.Guid> { public global::Rask.Values.Moment CreatedAt { get; } public global::Rask.Values.Moment UpdatedAt { get; } }
                public sealed class Member : Rask.Data.Aggregate<System.Guid>, Rask.Data.IUser { }
                public abstract class BaseUser : Rask.Auth.UserAggregate<System.Guid> { }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.Diagnostics);
        Assert.False(run.HasGeneratedSource("__RaskAuthUser"));
    }
}
