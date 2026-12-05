using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>Finding the app's user — the aggregate that says IUser — and generating its account into it.</summary>
public class AuthUserGeneratorTests
{
    private static readonly string[] References = ["Rask.Wire", "Rask.Data", "Rask.Cqrs", "Rask.Core", "Rask.Auth.Api", "Microsoft.EntityFrameworkCore"];

    private static GeneratorRun Run(string source) => GeneratorHarness.Run(source, new AuthUserGenerator(), References);

    [Fact]
    public void The_one_user_is_named_to_the_accounts()
    {
        const string source = """
            namespace Shop
            {
                public sealed partial class User : Rask.Data.Aggregate<System.Guid>, Rask.Data.IUser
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
    public void The_user_gets_the_account_s_members_and_traits_in_its_own_partial()
    {
        const string source = """
            namespace Shop
            {
                public sealed partial class User : Rask.Data.Aggregate<System.Guid>, Rask.Data.IUser
                {
                }
            }
            """;

        var run = Run(source);

        var members = run.GeneratedSource("User.Account");
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("partial class User : global::Rask.Data.IHasTimestamps, global::Rask.Data.IVersioned, global::Rask.Data.IDeletable, global::Rask.Auth.IAccount", members, StringComparison.Ordinal);
        Assert.Contains("public string Email { get; private set; } = \"\";", members, StringComparison.Ordinal);
        Assert.Contains("public global::Rask.Auth.PasswordHash Password { get; private set; } = global::Rask.Auth.PasswordHash.None;", members, StringComparison.Ordinal);
        Assert.Contains("public global::Rask.Values.Timestamp? EmailConfirmedAt { get; private set; }", members, StringComparison.Ordinal);
        Assert.Contains("public global::Rask.Values.Timestamp? PasswordChangedAt { get; private set; }", members, StringComparison.Ordinal);
        Assert.Contains("public global::System.Collections.Generic.IReadOnlyList<string> Roles { get; private set; } = [];", members, StringComparison.Ordinal);
        Assert.Contains("private global::System.Guid TenantKey { get; set; }", members, StringComparison.Ordinal);
        Assert.Contains("public void GrantRole(global::Rask.Role role)", members, StringComparison.Ordinal);
        Assert.Contains("void global::Rask.Auth.IAccount.Write(global::Rask.Auth.AccountWrite write)", members, StringComparison.Ordinal);
    }

    [Fact]
    public void A_claims_method_of_the_user_s_own_is_what_the_principal_carries()
    {
        const string source = """
            using System.Collections.Generic;
            using System.Security.Claims;
            namespace Shop
            {
                public sealed partial class User : Rask.Data.Aggregate<System.Guid>, Rask.Data.IUser
                {
                    public string Plan { get; private set; } = "free";
                    private IEnumerable<Claim> Claims() => [new("plan", Plan)];
                }
                public sealed partial class Member : Rask.Data.Aggregate<System.Guid>
                {
                }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Rask.Auth.IAccount.Claims() => Claims();", run.GeneratedSource("User.Account"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_user_keyed_by_text_is_named_with_its_key()
    {
        const string source = """
            namespace Shop
            {
                public readonly record struct Username(string Value);

                public sealed partial class User : Rask.Data.Aggregate<string>, Rask.Data.IUser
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

                public sealed partial class User : Rask.Data.Aggregate<UserId>, Rask.Data.IUser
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
        Assert.Contains("Id = global::Rask.Auth.AccountKeys.New<global::Shop.UserId>();", run.GeneratedSource("User.Account"), StringComparison.Ordinal);
    }

    // A user keyed by a number is one the app keeps itself: Rask.Auth carries the signed-in user as a Guid, so it is never
    // an account — no account members, no naming to Rask.Auth, sign-in not wired — and it need not be partial.
    [Theory]
    [InlineData("int", "")]
    [InlineData("long", "")]
    [InlineData("UserId", "public readonly partial record struct UserId(int Value);")]
    [InlineData("UserId", "public readonly partial record struct UserId(long Value);")]
    public async Task A_user_keyed_by_a_number_gets_no_account_and_no_sign_in(string key, string declaration)
    {
        var source = $$"""
            namespace Shop
            {
                {{declaration}}

                public sealed class User : Rask.Data.Aggregate<{{key}}>, Rask.Data.IUser { }
            }
            """;

        var run = Run(source);
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new PartialUserAnalyzer(), source);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.False(run.HasGeneratedSource("__RaskAuthUser"));
        Assert.False(run.HasGeneratedSource("User.Account"));
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void Two_user_types_are_RASK074_and_wire_nothing()
    {
        const string source = """
            namespace Shop
            {
                public sealed partial class User : Rask.Data.Aggregate<System.Guid>, Rask.Data.IUser { }
                public sealed partial class Admin : Rask.Data.Aggregate<System.Guid>, Rask.Data.IUser { }
            }
            """;

        var run = Run(source);

        Assert.Contains(run.Diagnostics, d => d.Id == "RASK074");
        Assert.False(run.HasGeneratedSource("__RaskAuthUser"));
    }

    [Fact]
    public void An_aggregate_that_does_not_say_IUser_is_not_a_user()
    {
        const string source = """
            namespace Shop
            {
                public sealed partial class Customer : Rask.Data.Aggregate<System.Guid>, Rask.Data.IHasTimestamps { }
                public abstract partial class BaseUser : Rask.Data.Aggregate<System.Guid>, Rask.Data.IUser { }
            }
            """;

        var run = Run(source);

        Assert.Empty(run.Diagnostics);
        Assert.False(run.HasGeneratedSource("__RaskAuthUser"));
    }

    [Fact]
    public async Task A_user_that_is_not_partial_is_a_RASK240_error_and_gets_nothing()
    {
        const string source = """
            namespace Shop
            {
                public sealed class User : Rask.Data.Aggregate<System.Guid>, Rask.Data.IUser { }
                public sealed class Customer : Rask.Data.Aggregate<System.Guid> { }
            }
            """;

        var run = Run(source);
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new PartialUserAnalyzer(), source);

        Assert.False(run.HasGeneratedSource("__RaskAuthUser"));
        var reported = Assert.Single(diagnostics);
        Assert.Equal("RASK240", reported.Id);
        Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, reported.Severity);
        Assert.StartsWith("'User' says IUser", reported.GetMessage(), StringComparison.Ordinal);
    }
}
