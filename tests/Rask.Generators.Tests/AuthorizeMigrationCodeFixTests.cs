using Rask.Batteries.Generators;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK224 quick-fix moves the obsolete roles of an aggregate's <c>Configure</c> to <c>[Authorize]</c>; the RASK227
///     quick-fix turns an obsolete generated <c>MayX</c> into <c>await Current.IsAuthorized&lt;X&gt;(…)</c>.
/// </summary>
public class AuthorizeMigrationCodeFixTests
{
    private static readonly string[] References =
    [
        "Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational",
        "Microsoft.AspNetCore.Authorization",
    ];

    private static string Shelf(string configure, string attributes = "") => $$"""
        using System;
        using System.Collections.Generic;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Shop;
        public static class Roles { public const string Admin = "Admin"; }
        {{attributes}}
        public sealed class Shelf : Aggregate<Guid>, IVersioned, IDeletable
        {
            public string Name { get; private set; } = "";
            public void Empty() => Name = "";
            protected override async IAsyncEnumerable<Problem> DeletionRules()
            {
                await System.Threading.Tasks.Task.Yield();
                yield break;
            }
            private static Shelf Create(string name) => new() { Name = name };
            {{configure}}
        }
        """;

    [Fact]
    public async Task The_RASK224_fix_puts_a_steps_roles_on_the_step_and_takes_the_call_out()
    {
        var source = Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b)
            {
                b.Operation(s => s.Empty, roles: Roles.Admin);
            }
            """);

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new WriteRolesToAuthorizeCodeFixProvider(), "RASK224", source, References);

        Assert.Contains("[Authorize(Roles = Roles.Admin)]", fixedSource, StringComparison.Ordinal);
        Assert.Contains("using Microsoft.AspNetCore.Authorization;", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("roles:", fixedSource, StringComparison.Ordinal);
        Assert.True(
            fixedSource.IndexOf("[Authorize(Roles = Roles.Admin)]", StringComparison.Ordinal) <
            fixedSource.IndexOf("public void Empty()", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_RASK224_fix_keeps_how_the_step_runs_when_the_call_says_more()
    {
        var source = Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b)
            {
                b.Operation(s => s.Empty, roles: Roles.Admin, forUpdate: true);
            }
            """);

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new WriteRolesToAuthorizeCodeFixProvider(), "RASK224", source, References);

        Assert.Contains("b.Operation(s => s.Empty, forUpdate: true);", fixedSource, StringComparison.Ordinal);
        Assert.Contains("[Authorize(Roles = Roles.Admin)]", fixedSource, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("b.Operation(nameof(Create), roles: Roles.Admin);", "private static Shelf Create(")]
    [InlineData("b.Operation(\"Delete\", roles: Roles.Admin);", "protected override async IAsyncEnumerable<Problem> DeletionRules()")]
    public async Task The_RASK224_fix_puts_the_roles_of_a_named_write_on_its_method(string call, string method)
    {
        var source = Shelf("public static void Configure(EntityTypeBuilder<Shelf> b)\n    {\n        " + call + "\n    }");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new WriteRolesToAuthorizeCodeFixProvider(), "RASK224", source, References);

        var attribute = fixedSource.IndexOf("[Authorize(Roles = Roles.Admin)]", StringComparison.Ordinal);
        Assert.True(attribute >= 0);
        Assert.True(attribute < fixedSource.IndexOf(method, StringComparison.Ordinal));
        Assert.DoesNotContain(call, fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK224_fix_puts_the_roles_of_every_write_on_the_aggregate()
    {
        var source = Shelf("public static void Configure(EntityTypeBuilder<Shelf> b) => b.Writes(roles: Roles.Admin);");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new WriteRolesToAuthorizeCodeFixProvider(), "RASK224", source, References);

        Assert.True(
            fixedSource.IndexOf("[Authorize(Roles = Roles.Admin)]", StringComparison.Ordinal) <
            fixedSource.IndexOf("public sealed class Shelf", StringComparison.Ordinal));
        Assert.DoesNotContain("Writes(", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK224_fix_turns_WrittenBy_on_a_class_into_Authorize()
    {
        var source = Shelf("", "[WrittenBy(Roles.Admin)]");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new WriteRolesToAuthorizeCodeFixProvider(), "RASK224", source, References);

        Assert.Contains("[Authorize(Roles = Roles.Admin)]", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("WrittenBy", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK227_fix_asks_Current_IsAuthorized_in_an_async_method()
    {
        var source = Shelf("") + """

            public static class Page
            {
                public static async System.Threading.Tasks.Task<bool> Offers() => Shelf.MayEmpty;
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixOverGeneratedAsync(
            new OperationGenerator(), new MayToIsAuthorizedCodeFixProvider(), "RASK227", source, References);

        Assert.Contains("=> await Current.IsAuthorized<Shelf>(nameof(Shelf.Empty));", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK227_fix_names_a_write_it_cannot_see_by_its_name()
    {
        var source = Shelf("") + """

            public static class Page
            {
                public static async System.Threading.Tasks.Task<bool> Offers() => Shelf.MayCreate;
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixOverGeneratedAsync(
            new OperationGenerator(), new MayToIsAuthorizedCodeFixProvider(), "RASK227", source, References);

        Assert.Contains("=> await Current.IsAuthorized<Shelf>(\"Create\");", fixedSource, StringComparison.Ordinal);
    }
}
