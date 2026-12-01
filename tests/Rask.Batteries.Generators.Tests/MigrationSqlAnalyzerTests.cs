using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// RASK213: a migration that sends hand-written SQL, unless it is at or before the one
/// <c>&lt;RaskLegacyMigrationsThrough&gt;</c> names.
/// </summary>
public sealed class MigrationSqlAnalyzerTests
{
    private const string Through = "build_property.RaskLegacyMigrationsThrough";

    private static string Migration(string id, string up) => $$"""
        using Microsoft.EntityFrameworkCore.Migrations;
        namespace Shop.Migrations;
        [Migration("{{id}}")]
        public partial class Step : Migration
        {
            protected override void Up(MigrationBuilder migrationBuilder)
            {
                {{up}}
            }
        }
        """;

    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string source, string? through = null) =>
        ModelStateAnalyzerHarness.RunAsync(
            new MigrationSqlAnalyzer(),
            source,
            path: "/app/Data/Migrations/Step.cs",
            properties: through is null ? null : new Dictionary<string, string> { [Through] = through });

    [Fact]
    public async Task A_migration_that_sends_SQL_is_RASK213_naming_a_data_step()
    {
        var source = Migration("20261202080000_FillPistols", "migrationBuilder.Sql(\"UPDATE Tanks SET Pistols = 1\");");

        var diagnostics = await Analyzed(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK213", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Equal("Sql", diagnostic.Flagged());
        Assert.Contains("'20261202080000_FillPistols'", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("b.Data(", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("Db.Lock(name)", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("<RaskLegacyMigrationsThrough>", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("20261201093000_Initial", "20261201093000_Initial")]
    [InlineData("20261130120000_Older", "20261201093000_Initial")]
    [InlineData("20261201093000_Initial", "20261201093000")]
    public async Task A_migration_at_or_before_the_legacy_one_is_history_and_not_RASK213(string id, string through)
    {
        var source = Migration(id, "migrationBuilder.Sql(\"UPDATE Tanks SET Pistols = 1\");");

        var diagnostics = await Analyzed(source, through);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_migration_after_the_legacy_one_is_RASK213()
    {
        var source = Migration("20261202080000_FillPistols", "migrationBuilder.Sql(\"UPDATE Tanks SET Pistols = 1\");");

        var diagnostics = await Analyzed(source, "20261201093000_Initial");

        Assert.Equal("RASK213", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task A_migration_of_MigrationBuilders_own_operations_is_not_RASK213()
    {
        var source = Migration(
            "20261202080000_AddNotes",
            "migrationBuilder.AddColumn<int>(\"Pistols\", \"Tanks\", nullable: false, defaultValue: 0);");

        var diagnostics = await Analyzed(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_app_that_sets_RaskStrict_cannot_build_a_new_migration_with_SQL()
    {
        var strict = StrictConfig.Severity("RASK213");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new MigrationSqlAnalyzer(),
            Migration("20261202080000_FillPistols", "migrationBuilder.Sql(\"UPDATE Tanks SET Pistols = 1\");"),
            options => options.WithSpecificDiagnosticOptions([new("RASK213", strict)]));

        Assert.Equal(ReportDiagnostic.Error, strict);
        Assert.Equal(DiagnosticSeverity.Error, Assert.Single(diagnostics).Severity);
    }
}
