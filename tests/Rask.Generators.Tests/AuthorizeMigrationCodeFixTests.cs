using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The roles an aggregate's <c>Configure</c> named are gone, and so is the generated <c>MayX</c>: what the old spellings
///     meet now — CS1739, CS1061, CS0246, RASK227, CS0117 — is fixed to <c>[Authorize]</c> and
///     <c>await Current.IsAuthorized&lt;X&gt;(…)</c>.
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
        public sealed class Shelf : Aggregate<Guid>, IVersioned
        {
            public string Name { get; private set; } = "";
            public void Empty() => Name = "";
            protected override async IAsyncEnumerable<Problem> Deleting()
            {
                await System.Threading.Tasks.Task.Yield();
                yield break;
            }
            public static System.Threading.Tasks.Task<Shelf> Create(string name) => Create<Shelf>(() => new Shelf { Name = name });
            {{configure}}

            public new void Delete() => base.Delete();
        }
        """;

    [Fact]
    public async Task A_steps_named_roles_move_onto_the_step_and_the_call_goes()
    {
        var source = Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b)
            {
                b.Operation(s => s.Empty, roles: Roles.Admin);
            }
            """);

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new WriteRolesToAuthorizeCodeFixProvider(), "CS1739", source, References);

        Assert.Contains("[Authorize(Roles = Roles.Admin)]", fixedSource, StringComparison.Ordinal);
        Assert.Contains("using Microsoft.AspNetCore.Authorization;", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("roles:", fixedSource, StringComparison.Ordinal);
        Assert.True(
            fixedSource.IndexOf("[Authorize(Roles = Roles.Admin)]", StringComparison.Ordinal) <
            fixedSource.IndexOf("public void Empty()", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_step_keeps_how_it_runs_when_its_call_says_more_than_the_roles()
    {
        var source = Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b)
            {
                b.Operation(s => s.Empty, roles: Roles.Admin, forUpdate: true);
            }
            """);

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new WriteRolesToAuthorizeCodeFixProvider(), "CS1739", source, References);

        Assert.Contains("b.Operation(s => s.Empty, forUpdate: true);", fixedSource, StringComparison.Ordinal);
        Assert.Contains("[Authorize(Roles = Roles.Admin)]", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Roles_given_in_place_are_RASK227_and_move_onto_the_step()
    {
        var source = Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b)
            {
                b.Operation(s => s.Empty, Roles.Admin);
            }
            """);

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredRolesAnalyzer(), new WriteRolesToAuthorizeCodeFixProvider(), "RASK227", source, References);

        Assert.Contains("[Authorize(Roles = Roles.Admin)]", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("b.Operation(s => s.Empty, Roles.Admin)", fixedSource, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("b.Operation(nameof(Create), roles: Roles.Admin);", "public static System.Threading.Tasks.Task<Shelf> Create(")]
    [InlineData("b.Operation(\"Delete\", roles: Roles.Admin);", "protected override async IAsyncEnumerable<Problem> Deleting()")]
    public async Task A_named_writes_roles_move_onto_its_method(string call, string method)
    {
        var source = Shelf("public static void Configure(EntityTypeBuilder<Shelf> b)\n    {\n        " + call + "\n    }");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new WriteRolesToAuthorizeCodeFixProvider(), "CS1739", source, References);

        var attribute = fixedSource.IndexOf("[Authorize(Roles = Roles.Admin)]", StringComparison.Ordinal);
        Assert.True(attribute >= 0);
        Assert.True(attribute < fixedSource.IndexOf(method, StringComparison.Ordinal));
        Assert.DoesNotContain(call, fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_roles_of_every_write_move_onto_the_aggregate()
    {
        var source = Shelf("public static void Configure(EntityTypeBuilder<Shelf> b) => b.Writes(roles: Roles.Admin);");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new WriteRolesToAuthorizeCodeFixProvider(), "CS1061", source, References);

        Assert.True(
            fixedSource.IndexOf("[Authorize(Roles = Roles.Admin)]", StringComparison.Ordinal) <
            fixedSource.IndexOf("public sealed class Shelf", StringComparison.Ordinal));
        Assert.DoesNotContain("Writes(", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WrittenBy_on_a_class_becomes_Authorize()
    {
        var source = Shelf("", "[WrittenBy(Roles.Admin)]");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new WriteRolesToAuthorizeCodeFixProvider(), "CS0246", source, References);

        Assert.Contains("[Authorize(Roles = Roles.Admin)]", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("WrittenBy", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_May_read_in_an_async_method_asks_Current_IsAuthorized()
    {
        var source = Shelf("") + """

            public static class Page
            {
                public static async System.Threading.Tasks.Task<bool> Offers() => Shelf.MayEmpty;
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new MayToIsAuthorizedCodeFixProvider(), "CS0117", source, References);

        Assert.Contains("=> await Current.IsAuthorized<Shelf>(nameof(Shelf.Empty));", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_May_of_a_write_it_cannot_see_names_it_by_its_name()
    {
        // Create is a public opener the page sees; a private write it does not, so it is named by its name.
        var source = Shelf("private void Restock() => Name = Name.Trim();") + """

            public static class Page
            {
                public static async System.Threading.Tasks.Task<bool> Offers() => Shelf.MayRestock;
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new MayToIsAuthorizedCodeFixProvider(), "CS0117", source, References);

        Assert.Contains("=> await Current.IsAuthorized<Shelf>(\"Restock\");", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_Update_with_no_method_of_its_own_takes_its_Updating_hook_under_Fix_All()
    {
        var source = Shelf("""
            private void Updating() => Name = Name.Trim();
            public static void Configure(EntityTypeBuilder<Shelf> b)
            {
                b.Operation("Update", roles: Roles.Admin);
                b.Operation("Nowhere", roles: Roles.Admin);
            }
            """);

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAllAsync(new WriteRolesToAuthorizeCodeFixProvider(), "CS1739", source, References);

        Assert.True(
            fixedSource.IndexOf("[Authorize(Roles = Roles.Admin)]", StringComparison.Ordinal) <
            fixedSource.IndexOf("private void Updating()", StringComparison.Ordinal));
        Assert.DoesNotContain("b.Operation(\"Update\"", fixedSource, StringComparison.Ordinal);
        Assert.Contains("b.Operation(\"Nowhere\", roles: Roles.Admin);", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_write_with_no_method_to_carry_it_is_offered_no_fix()
    {
        var source = Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b)
            {
                b.Operation("Update", roles: Roles.Admin);
            }
            """);

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new WriteRolesToAuthorizeCodeFixProvider(), "CS1739", source, References);

        Assert.False(offered);
    }

    [Fact]
    public async Task Roles_inside_a_longer_expression_leave_the_rest_of_the_call()
    {
        var source = Shelf("""
            public static object Configure(EntityTypeBuilder<Shelf> b) => b.Operation(s => s.Empty, roles: Roles.Admin);
            """);

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new WriteRolesToAuthorizeCodeFixProvider(), "CS1739", source, References);

        Assert.Contains("b.Operation(s => s.Empty)", fixedSource, StringComparison.Ordinal);
        Assert.Contains("[Authorize(Roles = Roles.Admin)]", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WrittenBy_beside_another_attribute_goes_alone()
    {
        var source = Shelf("", "[WrittenBy(Roles.Admin), Serializable]");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new WriteRolesToAuthorizeCodeFixProvider(), "CS0246", source, References);

        Assert.Contains("Serializable", fixedSource, StringComparison.Ordinal);
        Assert.Contains("[Authorize(Roles = Roles.Admin)]", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("WrittenBy", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_type_that_is_not_WrittenBy_is_offered_no_fix()
    {
        var source = Shelf("", "[Missing(Roles.Admin)]");

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new WriteRolesToAuthorizeCodeFixProvider(), "CS0246", source, References);

        Assert.False(offered);
    }

    [Fact]
    public async Task A_May_read_in_an_async_lambda_asks_Current_IsAuthorized()
    {
        var source = Shelf("") + """

            public static class Page
            {
                public static Func<System.Threading.Tasks.Task<bool>> Offers() => async () => Shelf.MayEmpty;
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new MayToIsAuthorizedCodeFixProvider(), "CS0117", source, References);

        Assert.Contains("async () => await Current.IsAuthorized<Shelf>(nameof(Shelf.Empty))", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_May_read_in_an_async_local_function_asks_Current_IsAuthorized()
    {
        var source = Shelf("") + """

            public static class Page
            {
                public static System.Threading.Tasks.Task<bool> Offers()
                {
                    return Ask();
                    async System.Threading.Tasks.Task<bool> Ask() => Shelf.MayEmpty;
                }
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new MayToIsAuthorizedCodeFixProvider(), "CS0117", source, References);

        Assert.Contains("=> await Current.IsAuthorized<Shelf>(nameof(Shelf.Empty));", fixedSource, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static bool Offers() => Shelf.MayEmpty;")]
    [InlineData("public static async System.Threading.Tasks.Task<bool> Offers() => Roles.MayEmpty;")]
    [InlineData("public static async System.Threading.Tasks.Task<bool> Offers() => Shelf.Nope;")]
    public async Task A_May_read_where_no_await_fits_or_of_no_aggregate_is_offered_no_fix(string member)
    {
        var source = Shelf("") + "\npublic static class Page\n{\n    " + member + "\n}\n";

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new MayToIsAuthorizedCodeFixProvider(), "CS0117", source, References);

        Assert.False(offered);
    }
}
