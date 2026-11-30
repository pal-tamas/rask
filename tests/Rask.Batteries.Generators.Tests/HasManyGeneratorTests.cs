using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>public partial HasMany&lt;Chip&gt; Chips { get; }</c>: the empty collection Rask completes it with, what the other
///     generators make of it, and the declarations that cannot be completed (RASK194).
/// </summary>
public class HasManyGeneratorTests
{
    private const string Chip = """
        using System;
        using System.Collections.Generic;
        using Rask.Data;
        namespace Casino;

        public sealed class Chip : Entity<Guid>
        {
            public int Value { get; private set; }
            internal static Chip Worth(int value) => new() { Id = Guid.CreateVersion7(), Value = value };
        }

        """;

    private const string Table = Chip + """
        public sealed partial class Table : Aggregate<Guid>
        {
            /// <summary>The chips on the table.</summary>
            public partial HasMany<Chip> Chips { get; }

            internal partial HasMany<Chip> Spare { get; }

            public void Bet(int value) => Chips.Add(Chip.Worth(value));
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new HasManyGenerator(), new BelongsToGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data",
            "Rask.Cqrs",
            "Microsoft.EntityFrameworkCore");

    private static IEnumerable<string> Rask194(GeneratorRun run) =>
        run.Diagnostics.Where(static d => d.Id == "RASK194").Select(static d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void A_partial_HasMany_is_completed_with_the_empty_collection_under_the_declarations_access()
    {
        var run = Run(Table);

        var generated = run.GeneratedSource("Casino.Table.HasMany");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(Rask194(run));
        Assert.Contains("partial class Table\n{", generated.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("    public partial global::Rask.Data.HasMany<global::Casino.Chip> Chips { get => field; } = new();", generated, StringComparison.Ordinal);
        Assert.Contains("    internal partial global::Rask.Data.HasMany<global::Casino.Chip> Spare { get => field; } = new();", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_HasMany_in_a_nested_type_reopens_each_type_around_it()
    {
        var run = Run(Chip + """
            public static partial class Floor
            {
                public sealed partial class Pit : Aggregate<Guid>
                {
                    public partial HasMany<Chip> Chips { get; }
                }
            }
            """);

        var generated = run.GeneratedSource("Casino.Floor.Pit.HasMany").ReplaceLineEndings("\n");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("partial class Floor\n{\n    partial class Pit\n    {\n        public partial", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_older_form_and_a_hand_written_implementing_half_are_left_alone()
    {
        var run = Run(Chip + """
            public sealed class Old : Aggregate<Guid>
            {
                public HasMany<Chip> Chips { get; } = new();
            }

            public sealed partial class Hand : Aggregate<Guid>
            {
                public partial HasMany<Chip> Chips { get; }
                public partial HasMany<Chip> Chips { get => field; } = [];
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.False(run.HasGeneratedSource(".HasMany"));
    }

    [Theory]
    [InlineData("public sealed class Table : Aggregate<Guid>", "public partial HasMany<Chip> Chips { get; }", "'Table' is not partial, so the children cannot be added to it")]
    [InlineData("public sealed partial class Table : Aggregate<Guid>", "public partial HasMany<Chip> Chips { get; set; }", "it is not declared 'partial HasMany<Chip> Chips { get; }'")]
    [InlineData("public sealed partial class Table : Aggregate<Guid>", "public partial HasMany<Chip>? Chips { get; }", "children are never null")]
    [InlineData("public sealed partial class Table : Aggregate<Guid>", "public static partial HasMany<Chip> Chips { get; }", "it is static")]
    public void A_declaration_Rask_cannot_complete_is_RASK194(string declaration, string member, string reason)
    {
        var run = Run(Chip + $$"""
            {{declaration}}
            {
                {{member}}
            }
            """);

        var message = Assert.Single(Rask194(run));
        Assert.StartsWith("'Table.Chips' cannot be a HasMany: ", message, StringComparison.Ordinal);
        Assert.Contains(reason, message, StringComparison.Ordinal);
        Assert.False(run.HasGeneratedSource("Casino.Table.HasMany"));
    }

    [Fact]
    public void The_read_face_and_the_registry_see_a_partial_HasMany_as_the_older_form()
    {
        var older = Run(Chip + """
            public sealed class Table : Aggregate<Guid>
            {
                public HasMany<Chip> Chips { get; } = new();
            }
            """);
        var declared = Run(Chip + """
            public sealed partial class Table : Aggregate<Guid>
            {
                public partial HasMany<Chip> Chips { get; }
            }
            """);

        Assert.Empty(declared.GeneratedCompileErrors());
        Assert.Equal(older.GeneratedSource("Casino_TableRead"), declared.GeneratedSource("Casino_TableRead"));
        Assert.Contains("Chips", declared.GeneratedSource("Casino_TableRead"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_child_referring_to_the_root_holding_it_in_a_partial_HasMany_is_still_RASK194()
    {
        var run = Run(Chip + """
            public sealed partial class Trip : Aggregate<Guid>
            {
                public partial HasMany<Leg> Legs { get; }
            }

            public sealed partial class Leg : Entity<Guid>
            {
                public partial BelongsTo<Trip> Trip { get; }
            }
            """);

        Assert.Contains(Rask194(run), static m => m.Contains("'Leg' is a child of 'Trip', which reaches it already", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_completed_HasMany_is_reported_by_none_of_the_children_rules()
    {
        var run = Run(Table + """

            public sealed class Croupier
            {
                public int Count(Table table) => table.Chips.Count;
            }
            """);
        var generated = run.RunResult.Results.SelectMany(static r => r.GeneratedSources)
            .Select(static s => CSharpSyntaxTree.ParseText(s.SourceText, new CSharpParseOptions(LanguageVersion.Latest), path: s.HintName));
        var compilation = run.Compilation.AddSyntaxTrees(generated);

        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(
                new InitializedHasManyAnalyzer(), new HandListedChildrenAnalyzer(), new ChildrenMutationAnalyzer(), new EntityCollectionExposureAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public void The_RASK194_descriptor_names_both_kinds_it_refuses()
    {
        var descriptor = PartialPropertySource.Rask194;

        Assert.Equal("A BelongsTo or HasMany cannot be generated", descriptor.Title.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
    }
}
