using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK378 quick-fix carries the version in a projected row: a <c>RowVersion Version</c> after the record's
///     <c>Id</c>, <c>d.Version</c> in its projection, and <c>using Rask.Values;</c> where it does not bind — and it is
///     not offered when another <c>new Row(…)</c> would lose its argument.
/// </summary>
public class ProjectedRowVersionCodeFixTests
{
    private static readonly string[] Assemblies = ["Rask.Data", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    private const string Fleet = """
        using System;
        using System.Collections.Generic;
        using System.Linq.Expressions;
        using System.Threading;
        using System.Threading.Tasks;
        using Rask.Core;
        using Rask.Data;
        namespace Fleet;

        public sealed class Driver : Aggregate<int>
        {
            public string Name { get; private set; } = "";
            public bool Active { get; private set; }
        }

        public static class DriverWrites
        {
            extension(Driver)
            {
                public static ModelQuery<Driver> Where(Expression<Func<Driver, bool>> filter) => null!;
                public static Task Delete(int id, Rask.Values.RowVersion? version = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
            }
        }

        """;

    [Fact]
    public async Task The_RASK378_fix_adds_the_version_after_the_rows_id_and_to_its_projection()
    {
        var source = Fleet + """
            public sealed record DriverRow(int Id, string Name);

            public sealed class Drivers : Component
            {
                private Query<List<DriverRow>> Rows => Query(() => Driver.Where(d => d.Active).Select(d => new DriverRow(d.Id, d.Name)));

                protected override Component? Render() => null;

                private Task Remove(DriverRow row) => Driver.Delete(row.Id);
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new ProjectedRowWriteAnalyzer(), new ProjectedRowVersionCodeFixProvider(), "RASK378", source, Assemblies);

        Assert.Contains("public sealed record DriverRow(int Id, RowVersion Version, string Name);", fixed_, StringComparison.Ordinal);
        Assert.Contains(".Select(d => new DriverRow(d.Id, d.Version, d.Name))", fixed_, StringComparison.Ordinal);
        Assert.Contains("using Rask.Values;", fixed_, StringComparison.Ordinal);
        var after = await CodeFixHarness.AnalyzerDiagnosticsAsync(new ProjectedRowWriteAnalyzer(), fixed_, Assemblies);
        Assert.DoesNotContain(after, static d => d.Id == "RASK378");
    }

    [Fact]
    public async Task The_RASK378_fix_is_not_offered_when_another_new_row_would_lose_its_argument()
    {
        var source = Fleet + """
            public sealed record DriverRow(int Id, string Name);

            public sealed class Drivers : Component
            {
                private static readonly DriverRow Sample = new(0, "sample");

                private Query<List<DriverRow>> Rows => Query(() => Driver.Where(d => d.Active).Select(d => new DriverRow(d.Id, d.Name)));

                protected override Component? Render() => null;

                private Task Remove(DriverRow row) => Driver.Delete(row.Id);
            }
            """;

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new ProjectedRowWriteAnalyzer(), new ProjectedRowVersionCodeFixProvider(), "RASK378", source, Assemblies);

        Assert.False(offered);
    }
}
