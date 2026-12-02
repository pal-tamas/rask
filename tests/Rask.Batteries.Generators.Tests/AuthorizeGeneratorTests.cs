using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     Who may write an aggregate is its <c>[Authorize]</c>: on the aggregate for every write, on a step or a factory for
///     that one, on <c>Deleting()</c> for the delete; <c>[AllowAnonymous]</c> opens one. Every entry asks its rule, and
///     every write's rule is told at start-up; a rule on a write the aggregate does not have is RASK214.
/// </summary>
public class AuthorizeGeneratorTests
{
    private const string Admin = "new global::Microsoft.AspNetCore.Authorization.AuthorizeAttribute { Roles = \"Admin\" }";

    [Fact]
    public void Authorize_on_the_aggregate_is_asked_by_every_entry_and_a_step_of_its_own_by_that_one()
    {
        var source = Shelf(classAttributes: "[Authorize(Roles = \"Admin\")]", rate: "[Authorize(Roles = \"Customer\")]");

        var run = Run(source);
        var generated = run.GeneratedSource("Shop.Shelf.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("IAuthorizeData[] __Rule0 = [" + Admin + "];", generated, StringComparison.Ordinal);
        Assert.Contains("IAuthorizeData[] __Rule1 = [new global::Microsoft.AspNetCore.Authorization.AuthorizeAttribute { Roles = \"Customer\" }];", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Build<global::Shop.Shelf>(\"Create\", ShelfOperations.__Rule0, null,", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Run<global::Shop.Shelf>(\"Empty\", ShelfOperations.__Rule0, id!, version,", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Run<global::Shop.Shelf>(\"Rate\", ShelfOperations.__Rule1, id!, version,", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Remove<global::Shop.Shelf>(\"Delete\", ShelfOperations.__Rule0, id!, version, cancellationToken);", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_writes_rule_is_told_at_start_up_by_its_name()
    {
        var source = Shelf(classAttributes: "[Authorize(Roles = \"Admin\")]", rate: "[AllowAnonymous]");

        var generated = Run(source).GeneratedSource("Shop.Shelf.Operations");

        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Authorized<global::Shop.Shelf>(", generated, StringComparison.Ordinal);
        Assert.Contains("[\"Save\"] = ShelfOperations.__Rule0,", generated, StringComparison.Ordinal);
        Assert.Contains("[\"Delete\"] = ShelfOperations.__Rule0,", generated, StringComparison.Ordinal);
        Assert.Contains("[\"Rate\"] = [],", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void AllowAnonymous_on_a_step_opens_it_under_a_rule_for_every_write()
    {
        var source = Shelf(classAttributes: "[Authorize(Roles = \"Admin\")]", rate: "[AllowAnonymous]");

        var generated = Run(source).GeneratedSource("Shop.Shelf.Operations");

        Assert.Contains("GeneratedOperations.Run<global::Shop.Shelf>(\"Rate\", null, id!, version,", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_policy_is_passed_to_the_entry_with_the_roles_beside_it()
    {
        var source = Shelf(classAttributes: "[Authorize(Roles = \"Admin\")][Authorize(Policy = \"OwnsShelf\")]");

        var generated = Run(source).GeneratedSource("Shop.Shelf.Operations");

        Assert.Contains(
            "__Rule0 = [" + Admin + ", new global::Microsoft.AspNetCore.Authorization.AuthorizeAttribute { Policy = \"OwnsShelf\" }];",
            generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Authorize_on_Deleting_is_the_rule_of_the_delete_alone()
    {
        var source = Shelf(deleting: "[Authorize(Roles = \"Owner\")] private void Deleting() { }");

        var generated = Run(source).GeneratedSource("Shop.Shelf.Operations");

        Assert.Contains("GeneratedOperations.Remove<global::Shop.Shelf>(\"Delete\", ShelfOperations.__Rule0, id!, version, cancellationToken);", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Build<global::Shop.Shelf>(\"Create\", null, null,", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Authorize_on_a_base_class_closes_every_write_and_the_aggregates_own_wins_over_it()
    {
        const string Base = """
            [Authorize(Roles = "Curator")]
            public abstract class Curated : Aggregate<Guid>;
            """;

        var inherited = Run(Shelf(baseType: "Curated", traits: Base)).GeneratedSource("Shop.Shelf.Operations");
        var own = Run(Shelf(baseType: "Curated", traits: Base, classAttributes: "[Authorize(Roles = \"Admin\")]")).GeneratedSource("Shop.Shelf.Operations");

        Assert.Contains("Roles = \"Curator\"", inherited, StringComparison.Ordinal);
        Assert.Contains("Roles = \"Admin\"", own, StringComparison.Ordinal);
        Assert.DoesNotContain("Curator", own, StringComparison.Ordinal);
    }

    [Fact]
    public void An_authorize_attribute_of_the_apps_own_on_an_interface_closes_every_write()
    {
        const string Trait = """
            [AttributeUsage(AttributeTargets.Interface | AttributeTargets.Class)]
            public sealed class HarbourOnlyAttribute : AuthorizeAttribute;

            [HarbourOnly(Roles = "Harbourmaster")]
            public interface IHarbourOwned;
            """;

        var run = Run(Shelf(trait: "IHarbourOwned", traits: Trait));
        var generated = run.GeneratedSource("Shop.Shelf.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Roles = \"Harbourmaster\"", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Build<global::Shop.Shelf>(\"Create\", ShelfOperations.__Rule0, null,", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_shared_row_asks_admin_of_every_write_unless_the_aggregate_says_otherwise()
    {
        const string Tenant = """
            public sealed class Company : Aggregate<Guid>;
            """;

        var shared = Run(Shelf(trait: "ISharedBy<Company>", traits: Tenant)).GeneratedSource("Shop.Shelf.Operations");
        var open = Run(Shelf(trait: "ISharedBy<Company>", traits: Tenant, classAttributes: "[AllowAnonymous]")).GeneratedSource("Shop.Shelf.Operations");

        Assert.Contains("Roles = \"admin\"", shared, StringComparison.Ordinal);
        Assert.DoesNotContain("\"admin\"", open, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_whose_writes_say_nothing_tells_every_write_open()
    {
        var generated = Run(Shelf()).GeneratedSource("Shop.Shelf.Operations");

        Assert.DoesNotContain("__Rule0", generated, StringComparison.Ordinal);
        Assert.Contains("[\"Create\"] = [],", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Build<global::Shop.Shelf>(\"Create\", null, null,", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_obsolete_roles_in_Configure_are_still_asked_and_a_methods_Authorize_wins_over_them()
    {
        var source = Shelf(
            configure: """
                       #pragma warning disable RASK216
                       public static void Configure(EntityTypeBuilder<Shelf> b)
                       {
                           b.Writes(roles: "Admin");
                           b.Operation(s => s.Rate, roles: "Customer");
                       }
                       #pragma warning restore RASK216
                       """,
            rate: "[Authorize(Roles = \"Critic\")]");

        var generated = Run(source).GeneratedSource("Shop.Shelf.Operations");

        Assert.Contains("Roles = \"Admin\"", generated, StringComparison.Ordinal);
        Assert.Contains("Roles = \"Critic\"", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Customer", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_generated_May_is_obsolete_and_answers_the_roles()
    {
        var generated = Run(Shelf(classAttributes: "[Authorize(Roles = \"Admin\")]")).GeneratedSource("Shop.Shelf.Operations");

        Assert.Contains("DiagnosticId = \"RASK219\"", generated, StringComparison.Ordinal);
        Assert.Contains("public static bool MayEmpty => global::Rask.Data.GeneratedOperations.Admits(ShelfOperations.__Rule0);", generated, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Writes_roles_that_are_not_a_constant_are_RASK172_and_no_entry_is_left_open()
    {
        var source = Shelf(configure: """
            private static readonly string Admins = "Admin";
            #pragma warning disable RASK216
            public static void Configure(EntityTypeBuilder<Shelf> b) => b.Writes(roles: Admins);
            #pragma warning restore RASK216
            """);

        var run = Run(source);
        var diagnostics = await Analyze(source, new UnreadConfigurationAnalyzer());

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK172");
        Assert.Contains("its roles are not a constant", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.False(run.HasGeneratedSource("Shop.Shelf.Operations"));
    }

    [Theory]
    [InlineData("Find", "a name Rask's own writes and conventions take")]
    [InlineData("IsFull", "'IsFull' gets no entry")]
    public void A_rule_on_a_method_that_is_no_write_is_RASK214(string name, string why)
    {
        const string Rule = "[Authorize(Roles = \"Admin\")]";
        var source = string.Equals(name, "IsFull", StringComparison.Ordinal) ? Shelf(isFull: Rule) : Shelf(extra: Rule + " public bool Find() => true;");

        var run = Run(source);

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK214");
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains($"'Shelf' gives a rule to '{name}'", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains(why, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_rule_on_the_delete_hook_of_an_aggregate_that_cannot_be_deleted_is_RASK214()
    {
        var run = Run("""
            using Microsoft.AspNetCore.Authorization;
            using Rask.Data;
            namespace Shop
            {
                public sealed class Tag : Aggregate<System.Guid>, IVersioned
                {
                    public string Name { get; private set; } = "";
                    [Authorize(Roles = "Admin")] private void Deleting() { }
                }
            }
            """);

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK214");

        Assert.Contains("neither IDeletable nor ISoftDeletes", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    // A versioned shelf that is updatable and deletable, with a default Create and Update, a step of its own (Empty), a
    // step meant for customers (Rate) and a question (IsFull) — its attributes, Configure, and any trait, given.
    private static string Shelf(
        string configure = "",
        string? trait = null,
        string traits = "",
        string classAttributes = "",
        string rate = "",
        string deleting = "",
        string isFull = "",
        string extra = "",
        string baseType = "Aggregate<Guid>") => $$"""
        using System;
        using Microsoft.AspNetCore.Authorization;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Shop
        {
            {{traits}}

            {{classAttributes}}
            public sealed class Shelf : {{baseType}}, IVersioned, IUpdatable, IDeletable{{(trait is null ? "" : ", " + trait)}}
            {
                public string Name { get; private set; } = "";
                public int Stars { get; private set; }
                public void Empty() => Name = "";
                {{rate}} public void Rate(int stars) => Stars = stars;
                {{isFull}} public bool IsFull() => Name.Length > 0;
                {{deleting}}
                {{extra}}
                {{configure}}
            }
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational",
            "Microsoft.AspNetCore.Authorization");

    // The analyzer runs over the snippet AND the entries the generator writes for it, as a build does.
    private static async Task<IReadOnlyList<Diagnostic>> Analyze(string source, DiagnosticAnalyzer analyzer)
    {
        var run = Run(source);
        var generated = run.RunResult.Results
            .SelectMany(static r => r.GeneratedSources)
            .Select(static g => CSharpSyntaxTree.ParseText(g.SourceText, new CSharpParseOptions(LanguageVersion.Latest), path: g.HintName));
        return await run.Compilation.AddSyntaxTrees(generated)
            .WithAnalyzers(ImmutableArray.Create(analyzer))
            .GetAnalyzerDiagnosticsAsync();
    }
}
