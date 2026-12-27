using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK379: the retired <c>X.New(…)</c> is an error that says what replaced it, and the quick-fix writes the entry where
///     the save follows at once — one, or many — and only there.
/// </summary>
public class RetiredNewTests
{
    private static readonly string[] Assemblies = ["Rask.Data", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    [Fact]
    public async Task New_on_an_aggregate_is_RASK379_naming_the_entry_and_its_many_form()
    {
        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredNewAnalyzer(), Source("var truck = Truck.New(row);"), Assemblies);

        var d = Assert.Single(diagnostics);
        Assert.Equal(("RASK379", DiagnosticSeverity.Error), (d.Id, d.Severity));
        Assert.Contains("'Truck.Create(…)' makes one", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'Truck.Create(rows)'", d.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_method_group_is_reported_too_and_a_New_of_the_apps_own_or_of_another_type_is_not()
    {
        var handed = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredNewAnalyzer(), Source("var trucks = rows.Select(Truck.New);"), Assemblies);
        var own = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredNewAnalyzer(), Source("var van = Van.New(); var other = Depot.New();"), Assemblies);

        Assert.Single(handed);
        Assert.Empty(own);
    }

    [Theory]
    [InlineData("var truck = Truck.New(row);\n        await truck.Save();\n        Use(truck);", "var truck = await Truck.Create(row);\n        Use(truck);")]
    [InlineData("await Truck.New(row).Save();", "await Truck.Create(row);")]
    [InlineData("var truck = await Truck.New(row).Save();", "var truck = await Truck.Create(row);")]
    [InlineData("await Truck.New(\"ABC\").Save(cancellationToken: ct);", "await Truck.Create(\"ABC\", cancellationToken: ct);")]
    [InlineData("foreach (var each in rows)\n        {\n            await Truck.New(each).Save();\n        }", "foreach (var each in rows)\n        {\n            await Truck.Create(each);\n        }")]
    [InlineData("await using var db = Db();\n        db.AddRange(rows.Select(r => Truck.New(r)));\n        await db.SaveChangesAsync();", "await Truck.Create(rows);")]
    [InlineData("await using var db = Db();\n        db.AddRange(rows.Select(Truck.New));\n        await db.SaveChangesAsync(ct);", "await Truck.Create(rows, cancellationToken: ct);")]
    [InlineData("await using var db = Db();\n        db.Set<Truck>().AddRange(plates.Select(p => Truck.New(new TruckRow(p))));\n        await db.SaveChangesAsync(ct);", "await Truck.Create(plates.Select(p => new TruckRow(p)), cancellationToken: ct);")]
    public async Task The_fix_writes_the_entry_where_the_save_follows_at_once(string written, string expected)
    {
        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredNewAnalyzer(), new RetiredNewCodeFixProvider(), "RASK379", Source(written), Assemblies);

        Assert.Equal(Source(expected), fixed_);
    }

    [Theory]
    [InlineData("var truck = Truck.New(row);\n        truck.Paint();\n        await truck.Save();")]
    [InlineData("await Truck.New(row).Save(db: Db());")]
    [InlineData("await Truck.New(row).Save(cancellationToken: ct);")]
    [InlineData("await Truck.New(1, 2).Save();")]
    [InlineData("await using var db = Db();\n        db.Add(new object());\n        db.AddRange(rows.Select(r => Truck.New(r)));\n        await db.SaveChangesAsync();")]
    [InlineData("shared.AddRange(rows.Select(r => Truck.New(r)));\n        await shared.SaveChangesAsync();")]
    [InlineData("await using var db = Db();\n        db.AddRange(plates.Select(p => Truck.New(p)));\n        await db.SaveChangesAsync();")]
    [InlineData("var trucks = rows.Select(r => Truck.New(r)).ToList();")]
    public async Task The_fix_is_not_offered_where_the_entry_would_not_do_the_same(string written)
    {
        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new RetiredNewAnalyzer(), new RetiredNewCodeFixProvider(), "RASK379", Source(written), Assemblies);

        Assert.False(offered);
    }

    [Fact]
    public async Task Fix_all_writes_every_one_of_a_document()
    {
        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new RetiredNewAnalyzer(), new RetiredNewCodeFixProvider(), "RASK379",
            Source("await Truck.New(row).Save();\n        var truck = Truck.New(row);\n        await truck.Save();"), Assemblies);

        Assert.Equal(Source("await Truck.Create(row);\n        var truck = await Truck.Create(row);"), fixed_);
    }

    // The flattened Create is the generator's, which does not run here, so it is written out as it writes it.
    private static string Source(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.EntityFrameworkCore;
        using Rask.Data;
        namespace Fleet;

        public sealed record TruckRow(string Plate);

        public sealed class Truck : Aggregate<Guid>
        {
            public string Plate { get; private set; } = "";
            public void Paint() { }
            public static Task<Truck> Create(TruckRow row) => Create<Truck>(() => new Truck { Plate = row.Plate });
        }

        public sealed class Van : Aggregate<Guid>
        {
            public static int New() => 1;
        }

        public static class Depot
        {
            public static int New() => 1;
        }

        public static class TruckOperations
        {
            extension(Truck)
            {
                public static Task<Truck> Create(string plate, CancellationToken cancellationToken = default) => null!;
            }
        }

        public static class Loader
        {
            private static DbContext Db() => null!;
            private static void Use(Truck truck) { }

            public static async Task Run(TruckRow row, List<TruckRow> rows, string[] plates, DbContext shared, CancellationToken ct)
            {
                {{body}}
            }
        }
        """.Replace("\r\n", "\n", StringComparison.Ordinal);
}
