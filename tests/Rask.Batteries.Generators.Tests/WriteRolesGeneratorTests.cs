using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     Who may write an aggregate: every generated entry asks its own roles or, naming none, the ones every write asks
///     (<c>b.Writes(roles: …)</c>, <c>[WrittenBy(…)]</c> on a type it inherits); the writes that are no entry are told
///     them at start-up; roles named for a write the aggregate does not have are RASK214.
/// </summary>
public class WriteRolesGeneratorTests
{
    [Fact]
    public void Writes_roles_are_asked_by_every_entry_that_names_none_of_its_own()
    {
        var run = Run(Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b)
            {
                b.Writes(roles: "Admin");
                b.Operation(s => s.Rate, roles: "Customer");
            }
            """));

        var generated = run.GeneratedSource("Shop.Shelf.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("GeneratedOperations.Build<global::Shop.Shelf>(\"Create\", \"Admin\", null,", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Run<global::Shop.Shelf>(\"Update\", \"Admin\", id!, version,", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Run<global::Shop.Shelf>(\"Empty\", \"Admin\", id!, version,", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Run<global::Shop.Shelf>(\"Rate\", \"Customer\", id!, version,", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Remove<global::Shop.Shelf>(\"Delete\", \"Admin\", id!, version, cancellationToken);", generated, StringComparison.Ordinal);
        Assert.Contains("public static bool MayCreate => global::Rask.Data.GeneratedOperations.Admits(\"Admin\");", generated, StringComparison.Ordinal);
        Assert.Contains("public static bool MayRate => global::Rask.Data.GeneratedOperations.Admits(\"Customer\");", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_roles_are_told_to_the_writes_that_are_no_entry()
    {
        var run = Run(Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b) => b.Writes("Admin");
            """));

        var generated = run.GeneratedSource("Shop.Shelf.Operations");

        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.WrittenBy<global::Shop.Shelf>(\"Admin\", \"Admin\", \"Admin\", \"Admin\");", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_roles_of_Create_Update_and_Delete_are_told_to_the_writes_that_are_no_entry()
    {
        var run = Run(Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b)
            {
                b.Operation("Create", roles: "Buyer");
                b.Operation("Update", roles: "Editor");
                b.Operation("Delete", roles: "Owner");
            }
            """));

        var generated = run.GeneratedSource("Shop.Shelf.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("GeneratedOperations.WrittenBy<global::Shop.Shelf>(\"Buyer\", \"Editor\", \"Owner\", null);", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Run<global::Shop.Shelf>(\"Update\", \"Editor\", id!, version,", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Run<global::Shop.Shelf>(\"Empty\", null, id!, version,", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_whose_writes_name_no_roles_tells_nothing_at_start_up()
    {
        var run = Run(Shelf(""));

        var generated = run.GeneratedSource("Shop.Shelf.Operations");

        Assert.DoesNotContain("WrittenBy<", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Build<global::Shop.Shelf>(\"Create\", null, null,", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Roles_on_an_interface_the_aggregate_implements_close_every_write()
    {
        var run = Run(Shelf("", "IShared", """
            [WrittenBy("admin")]
            public interface IShared { }
            """));

        var generated = run.GeneratedSource("Shop.Shelf.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("GeneratedOperations.Build<global::Shop.Shelf>(\"Create\", \"admin\", null,", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.Remove<global::Shop.Shelf>(\"Delete\", \"admin\", id!, version, cancellationToken);", generated, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.WrittenBy<global::Shop.Shelf>(\"admin\", \"admin\", \"admin\", \"admin\");", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_in_its_own_Configure_win_over_the_roles_an_interface_names()
    {
        var run = Run(Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b) => b.Writes(roles: "Curator");
            """, "IShared", """
            [WrittenBy("admin")]
            public interface IShared { }
            """));

        var generated = run.GeneratedSource("Shop.Shelf.Operations");

        Assert.Contains("GeneratedOperations.Build<global::Shop.Shelf>(\"Create\", \"Curator\", null,", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("\"admin\"", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_roles_open_one_write_to_anyone_under_roles_for_every_write()
    {
        var run = Run(Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b)
            {
                b.Writes(roles: "Admin");
                b.Operation(s => s.Rate, roles: "");
            }
            """));

        var generated = run.GeneratedSource("Shop.Shelf.Operations");

        Assert.Contains("GeneratedOperations.Run<global::Shop.Shelf>(\"Rate\", \"\", id!, version,", generated, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Writes_roles_that_are_not_a_constant_are_RASK172_and_no_entry_is_left_open()
    {
        var source = Shelf("""
            private static readonly string Admins = "Admin";
            public static void Configure(EntityTypeBuilder<Shelf> b) => b.Writes(roles: Admins);
            """);

        var run = Run(source);
        var diagnostics = await Analyze(source, new UnreadConfigurationAnalyzer());

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK172");
        Assert.Contains("'Writes' names roles for 'Shelf'", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("its roles are not a constant", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.False(run.HasGeneratedSource("Shop.Shelf.Operations"));
    }

    [Fact]
    public async Task Constant_writes_roles_in_the_aggregates_Configure_are_not_RASK172()
    {
        var diagnostics = await Analyze(Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b) => b.Writes(roles: "Admin");
            """), new UnreadConfigurationAnalyzer());

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK172");
    }

    [Theory]
    [InlineData("Find", "a name Rask's own writes and conventions take")]
    [InlineData("Save", "a name Rask's own writes and conventions take")]
    [InlineData("IsFull", "'IsFull' gets no entry")]
    [InlineData("Restock", "it declares no method named 'Restock'")]
    public void Roles_named_for_a_write_the_aggregate_does_not_have_are_RASK214(string name, string why)
    {
        var run = Run(Shelf($$"""
            public static void Configure(EntityTypeBuilder<Shelf> b) => b.Operation("{{name}}", roles: "Admin");
            """));

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK214");

        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains($"'Shelf' names roles for '{name}'", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains(why, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void Roles_for_the_delete_of_an_aggregate_that_cannot_be_deleted_are_RASK214()
    {
        var run = Run("""
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Shop
            {
                public sealed class Tag : Aggregate<System.Guid>, IVersioned
                {
                    public string Name { get; private set; } = "";
                    public static void Configure(EntityTypeBuilder<Tag> b) => b.Operation("Delete", roles: "Admin");
                }
            }
            """);

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK214");

        Assert.Contains("neither IDeletable nor ISoftDeletes", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void Roles_named_for_Create_Update_Delete_and_a_step_are_not_reported_as_RASK214()
    {
        var run = Run(Shelf("""
            public static void Configure(EntityTypeBuilder<Shelf> b)
            {
                b.Operation("Create", roles: "Admin");
                b.Operation("Update", roles: "Admin");
                b.Operation("Delete", roles: "Admin");
                b.Operation(s => s.Empty, roles: "Admin");
            }
            """));

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK214");
    }

    [Fact]
    public void Roles_that_are_no_constant_are_left_to_RASK172_and_not_reported_as_RASK214()
    {
        var run = Run(Shelf("""
            private static readonly string Admins = "Admin";
            public static void Configure(EntityTypeBuilder<Shelf> b) => b.Operation(s => s.Empty, roles: Admins);
            """));

        var generated = run.GeneratedSource("Shop.Shelf.Operations");

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK214");
        Assert.DoesNotContain(" Empty(", generated, StringComparison.Ordinal);
    }

    // A versioned shelf that is updatable and deletable, with a default Create and Update, a step of its own (Empty), a
    // step meant for customers (Rate) and a question (IsFull) — its Configure, and any trait, given.
    private static string Shelf(string configure, string? trait = null, string traits = "") => $$"""
        using System;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Shop
        {
            {{traits}}

            public sealed class Shelf : Aggregate<Guid>, IVersioned, IUpdatable, IDeletable{{(trait is null ? "" : ", " + trait)}}
            {
                public string Name { get; private set; } = "";
                public int Stars { get; private set; }
                public void Empty() => Name = "";
                public void Rate(int stars) => Stars = stars;
                public bool IsFull() => Name.Length > 0;
                {{configure}}
            }
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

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
