using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The gate's entry became a method — <c>Authorize.Role("admin")</c> is <c>Authorize(Role.Admin)</c> — and its loading
///     slot moved from <c>Authorizing</c> to <c>Checking</c>; the old spellings meet compiler errors, which this fixes.
/// </summary>
public class RetiredAuthorizeEntryCodeFixTests
{
    private static readonly string[] OldEntryErrors = ["CS0119", "CS0117", "CS0021"];

    private static string InComponent(string markup) => $$"""
        using Rask.Core;
        namespace Shop;
        public sealed class AdminBar : Component
        {
            protected override Component? Render() => {{markup}};
        }
        """;

    [Fact]
    public async Task A_role_gate_becomes_the_entry_called_with_the_role()
    {
        var source = InComponent("""Authorize.Role("admin")[Span["panel"]]""");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixForAnyAsync(new RetiredAuthorizeEntryCodeFixProvider(), OldEntryErrors, source);

        Assert.Contains("""=> Authorize(Role.Admin)[Span["panel"]];""", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Several_roles_become_one_Role_each_and_Authorizing_becomes_Checking()
    {
        var source = InComponent("""Authorize.Roles("admin", "editor").Authorized(_ => Span["tools"]).Authorizing(Span["…"])""");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixForAnyAsync(new RetiredAuthorizeEntryCodeFixProvider(), OldEntryErrors, source);

        Assert.Contains("""Authorize(Role.Admin, new Role("editor")).Authorized(_ => Span["tools"]).Checking[Span["…"]]""", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Authorizing", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Roles_that_are_not_literals_are_wrapped_as_written()
    {
        var source = """
            using Rask.Core;
            namespace Shop;
            public sealed class AdminBar : Component
            {
                private const string Admin = "admin";
                protected override Component? Render() => Authorize.Roles(Admin, "editor")[Span["tools"]];
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixForAnyAsync(new RetiredAuthorizeEntryCodeFixProvider(), OldEntryErrors, source);

        Assert.Contains("""Authorize(new Role(Admin), new Role("editor"))[Span["tools"]]""", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_gate_with_no_role_opens_with_an_empty_call()
    {
        var source = InComponent("""Authorize.Authorized(user => Span[user.Identity!.Name!]).NotAuthorized(Span["Sign in"])""");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixForAnyAsync(new RetiredAuthorizeEntryCodeFixProvider(), OldEntryErrors, source);

        Assert.Contains("""Authorize().Authorized(user => Span[user.Identity!.Name!]).NotAuthorized(Span["Sign in"])""", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_bare_indexer_gate_opens_with_an_empty_call()
    {
        var source = InComponent("""Authorize[Span["members"]]""");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixForAnyAsync(new RetiredAuthorizeEntryCodeFixProvider(), OldEntryErrors, source);

        Assert.Contains("""=> Authorize()[Span["members"]];""", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_Authorizing_step_on_a_new_gate_becomes_Checking()
    {
        var source = InComponent("""Authorize().Authorizing(Span["…"])[Span["members"]]""");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RetiredAuthorizeEntryCodeFixProvider(), "CS1061", source);

        Assert.Contains("""Authorize().Checking[Span["…"]][Span["members"]]""", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_Authorize_that_is_not_the_gate_is_left_alone()
    {
        const string source = """
            namespace Shop;
            public static class Authorize
            {
                public static int Level => 1;
            }
            public static class Use
            {
                public static int Read() => Authorize.Role("admin");
            }
            """;

        var offered = await CodeFixHarness.IsCompilerFixOfferedForAnyAsync(new RetiredAuthorizeEntryCodeFixProvider(), OldEntryErrors, source);

        Assert.False(offered);
    }
}
