using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK366: a property one word away from a name Rask reads by name and type — a stamp, the archive — is a warning, its
///     message says what Rask reads, and a deliberate near miss is suppressed where it is declared.
/// </summary>
public class NearMissNameAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Run(string members) =>
        ModelStateAnalyzerHarness.RunAsync(new NearMissNameAnalyzer(), $$"""
            using System;
            using System.Diagnostics.CodeAnalysis;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>
            {
                {{members}}
            }
            """);

    [Theory]
    [InlineData("public Moment? DeletedAt { get; }", "DeletedAt", "use ArchivedAt")]
    [InlineData("public Moment? ArchiveAt { get; }", "ArchiveAt", "rename it 'ArchivedAt'")]
    [InlineData("public Moment? ArchivedOn { get; }", "ArchivedOn", "rename it 'ArchivedAt'")]
    [InlineData("public bool Archived { get; private set; }", "Archived", "declare 'public Moment? ArchivedAt { get; }'")]
    [InlineData("public bool IsArchived { get; private set; }", "IsArchived", "declare 'public Moment? ArchivedAt { get; }'")]
    [InlineData("public Moment CreatedOn { get; }", "CreatedOn", "rename it 'CreatedAt'")]
    [InlineData("public Moment CreateAt { get; }", "CreateAt", "rename it 'CreatedAt'")]
    [InlineData("public Moment UpdatedOn { get; }", "UpdatedOn", "rename it 'UpdatedAt'")]
    [InlineData("public Moment ModifiedAt { get; }", "ModifiedAt", "rename it 'UpdatedAt'")]
    [InlineData("public DateTimeOffset CreatedAt { get; }", "CreatedAt", "a stamp and the archive are a Moment")]
    [InlineData("public string? ArchivedAt { get; }", "ArchivedAt", "a stamp and the archive are a Moment")]
    public async Task A_near_miss_is_a_warning_that_names_what_Rask_reads(string member, string flagged, string says)
    {
        var diagnostics = await Run(member);

        var warning = Assert.Single(diagnostics);
        Assert.Equal(("RASK366", DiagnosticSeverity.Warning), (warning.Id, warning.Severity));
        Assert.Equal(flagged, warning.Flagged());
        Assert.Contains(says, warning.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public Moment CreatedAt { get; }")]
    [InlineData("private Moment UpdatedAt { get; }")]
    [InlineData("public Moment? ArchivedAt { get; }")]
    [InlineData("public DateTime CreatedAt { get; }")]
    [InlineData("public Moment? ShippedAt { get; private set; }")]
    [InlineData("public static Moment CreatedOn => Moment.Now;")]
    public async Task The_names_Rask_reads_and_names_of_their_own_are_told_nothing(string member)
    {
        var diagnostics = await Run(member);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_class_that_is_no_entity_is_told_nothing()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new NearMissNameAnalyzer(), """
            using System;
            namespace Shop;
            public sealed class Import
            {
                public DateTime CreatedOn { get; set; }
                public DateTime? DeletedAt { get; set; }
            }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_deliberate_near_miss_is_suppressed_where_it_is_declared()
    {
        var diagnostics = await Run("""
            [SuppressMessage("Rask", "RASK366", Justification = "the supplier's own date, as their file sends it")]
                public Moment CreatedOn { get; }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_rename_is_offered_only_where_the_type_is_right_and_the_name_is_free()
    {
        var right = Assert.Single(await Run("public Moment CreatedOn { get; }"));
        var wrongType = Assert.Single(await Run("public bool Archived { get; private set; }"));
        var taken = Assert.Single(await Run("public Moment CreatedAt { get; }\n    public Moment CreatedOn { get; }"));

        Assert.Equal("CreatedAt", right.Properties[NearMissNameAnalyzer.MeantProperty]);
        Assert.False(wrongType.Properties.ContainsKey(NearMissNameAnalyzer.MeantProperty));
        Assert.False(taken.Properties.ContainsKey(NearMissNameAnalyzer.MeantProperty));
    }
}
