using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK378: a page's write keyed by a row its query projects to a type of the app's own is checked against nothing when
///     the row carries no Version — or when its query reads more than one aggregate, so whose version it holds cannot be
///     told. A row that carries it, a read face, and a call that gives the version itself are not reported.
/// </summary>
public class ProjectedRowWriteAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Analyze(string component) =>
        ModelStateAnalyzerHarness.RunAsync(
            new ProjectedRowWriteAnalyzer(),
            QueryStubs.Core + QueryStubs.Drivers + """

            namespace Fleet
            {
                using System.Linq;
                using System.Threading;
                using System.Threading.Tasks;
                using Rask.Core;
                using Rask.Values;

                public static class DriverVersionedOperations
                {
                    extension(Driver)
                    {
                        public static Task Rename(int id, RowVersion version, string name, CancellationToken cancellationToken = default) => Task.CompletedTask;
                        public static Task Delete(int id, RowVersion? version = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
                    }
                }

            """ + component + "\n}\n");

    [Fact]
    public async Task A_version_less_write_keyed_by_a_row_projected_with_no_version_is_RASK378_and_can_be_fixed()
    {
        var diagnostics = await Analyze("""
                public sealed record DriverRow(int Id, string Name);

                public sealed class Drivers : Component
                {
                    private Query<Rask.Data.Projection<Driver, DriverRow>> Rows => Query(() => Driver.Where(d => d.Active).Select(d => new DriverRow(d.Id, d.Name)));

                    protected override Component? Render() => this;

                    private Task Rename(DriverRow row) => Driver.Rename(row.Id, "Kovács");

                    private Task Remove(DriverRow row) => Driver.Delete(row.Id);
                }
            """);

        Assert.Equal(["row.Id", "row.Id"], diagnostics.Select(static d => d.Flagged()));
        Assert.All(diagnostics, static d =>
        {
            Assert.Equal(("RASK378", DiagnosticSeverity.Warning, "true"), (d.Id, d.Severity, d.Properties[ProjectedRowWriteAnalyzer.FixableProperty]));
            Assert.Equal("new DriverRow(d.Id, d.Name)", Assert.Single(d.AdditionalLocations).SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(d.AdditionalLocations[0].SourceSpan));
        });
    }

    [Fact]
    public async Task A_row_projected_with_its_version_a_read_face_and_a_call_giving_the_version_are_no_RASK378()
    {
        var diagnostics = await Analyze("""
                public sealed record DriverRow(int Id, RowVersion Version, string Name);

                public sealed record NameRow(int Id, string Name);

                public sealed class Drivers : Component
                {
                    private Query<Rask.Data.Projection<Driver, DriverRow>> Rows => Query(() => Driver.Where(d => d.Active).Select(d => new DriverRow(d.Id, d.Version, d.Name)));

                    private Query<Rask.Data.Projection<Driver, NameRow>> Names => Query(() => Driver.Where(d => d.Active).Select(d => new NameRow(d.Id, d.Name)));

                    protected override Component? Render() => this;

                    private Task Rename(DriverRow row) => Driver.Rename(row.Id, "Kovács");

                    private Task Given(NameRow row, RowVersion version) => Driver.Rename(row.Id, version, "Kovács");

                    private Task GivenDelete(NameRow row, RowVersion version) => Driver.Delete(row.Id, version);

                    private Task Face(Driver driver) => Driver.Rename(driver.Id, "Kovács");
                }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_row_projected_by_a_query_reading_more_than_one_aggregate_is_RASK378_with_a_version_and_no_fix()
    {
        var diagnostics = await Analyze("""
                public sealed record DriverRow(int Id, RowVersion Version, string Name);

                public sealed class Drivers : Component
                {
                    private Query<Rask.Data.Projection<Driver, DriverRow>> Rows => Query(() =>
                    {
                        Company? company = null;
                        return Driver.Where(d => d.Active && company != null).Select(d => new DriverRow(d.Id, d.Version, d.Name));
                    });

                    protected override Component? Render() => this;

                    private Task Rename(DriverRow row) => Driver.Rename(row.Id, "Kovács");
                }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(("RASK378", false), (diagnostic.Id, diagnostic.Properties.ContainsKey(ProjectedRowWriteAnalyzer.FixableProperty)));
        Assert.Contains("give the version in the call", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rows_id_handed_through_methods_of_the_page_to_a_version_less_write_is_RASK378_where_it_is_handed()
    {
        var diagnostics = await Analyze("""
                public sealed record DriverRow(int Id, string Name);

                public sealed class Drivers : Component
                {
                    private Query<Rask.Data.Projection<Driver, DriverRow>> Rows => Query(() => Driver.Where(d => d.Active).Select(d => new DriverRow(d.Id, d.Name)));

                    protected override Component? Render() => this;

                    private Task Press(DriverRow row) => Remove(row.Id);

                    private Task Confirmed(DriverRow row) => Asked("Sure?", row.Id);

                    private Task Asked(string question, int id) => Remove(id);

                    private Task Remove(int id) => Driver.Delete(id);
                }
            """);

        Assert.Equal(
            ["'Asked(\"Sure?\", row.Id)' is keyed by a row of 'DriverRow'", "'Remove(row.Id)' is keyed by a row of 'DriverRow'"],
            diagnostics.Select(static d => d.GetMessage().Split(" that ")[0]).Order(StringComparer.Ordinal));
        Assert.All(diagnostics, static d => Assert.Equal(("RASK378", "row.Id", true), (d.Id, d.Flagged(), d.Properties.ContainsKey(ProjectedRowWriteAnalyzer.FixableProperty))));
    }

    [Fact]
    public async Task A_rows_id_handed_to_a_method_that_writes_by_no_id_or_at_a_version_is_no_RASK378()
    {
        var diagnostics = await Analyze("""
                public sealed record DriverRow(int Id, string Name);

                public sealed class Drivers : Component
                {
                    private int _open;

                    private Query<Rask.Data.Projection<Driver, DriverRow>> Rows => Query(() => Driver.Where(d => d.Active).Select(d => new DriverRow(d.Id, d.Name)));

                    protected override Component? Render() => this;

                    private void Press(DriverRow row) => Open(row.Id);

                    private void Open(int id) => _open = id;

                    private Task Pressed(DriverRow row, RowVersion version) => Remove(row.Id, version);

                    private Task Remove(int id, RowVersion version) => Driver.Delete(id, version);
                }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_row_built_outside_any_query_is_no_RASK378()
    {
        var diagnostics = await Analyze("""
                public sealed record DriverRow(int Id, string Name);

                public sealed class Drivers : Component
                {
                    private readonly DriverRow _row = new(1, "Kovács");

                    protected override Component? Render() => this;

                    private Task Rename() => Driver.Rename(_row.Id, "Kovács");
                }
            """);

        Assert.Empty(diagnostics);
    }
}
