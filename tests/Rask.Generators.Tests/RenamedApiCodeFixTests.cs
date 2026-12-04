using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The quick-fix for a name Rask renamed before 1.0: the compiler's own CS0117, CS1061 and CS0234 at an app's call
///     site, put right with the new name — and only where the receiver is Rask's and has it.
/// </summary>
public class RenamedApiCodeFixTests
{
    private static readonly string[] JobsReferences =
        ["Rask.Jobs", "Rask.Cqrs", "Rask.Wire", "Rask.Data", "Microsoft.EntityFrameworkCore"];

    private const string Times = """
        using System;
        using Rask.Values;
        namespace Fuel;
        public static class Readings
        {
            public static Timestamp At(DateTime local) => Timestamp.FromWall(local);
            public static DateTime Back(Timestamp at, TimeZoneInfo zone) => at.WallIn(zone);
        }
        """;

    private const string Work = """
        using System.Threading.Tasks;
        using Rask.Jobs;
        namespace Fuel;
        public sealed record Import(string File) : IJob;
        public static class Imports
        {
            public static void Stop() => Jobs.Refuse("prices.csv has no header row");
            public static Task Write(IJobs jobs) => jobs.Add(new Import("a.csv"), null, null, null);
            public static Task<bool> Once(IJobs jobs) => jobs.AddUnlessWaiting(new Import("a.csv"), null, null, null);
            public static async Task Show() => await Jobs.Enqueue(new Import("b.csv")).Noticed("Import of b.csv");
        }
        """;

    [Fact]
    public async Task A_moment_made_from_the_wall_clock_is_now_made_from_local_time()
    {
        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS0117", Times);

        Assert.Contains("Timestamp.FromLocal(local)", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_moment_read_on_the_wall_clock_is_now_read_as_local_time()
    {
        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS1061", Times);

        Assert.Contains("at.LocalIn(zone)", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_job_that_refused_its_work_now_fails_it()
    {
        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS0117", Work, JobsReferences);

        Assert.Contains("Jobs.Fail(\"prices.csv has no header row\")", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_enqueues_where_the_queue_added_and_shows_where_a_job_was_noticed()
    {
        var fixedSource = await CodeFixHarness.ApplyCompilerFixAllAsync(new RenamedApiCodeFixProvider(), "CS1061", Work, JobsReferences);

        Assert.Contains("jobs.Enqueue(new Import(\"a.csv\"), null, null, null)", fixedSource, StringComparison.Ordinal);
        Assert.Contains("jobs.EnqueueUnlessWaiting(new Import(\"a.csv\"), null, null, null)", fixedSource, StringComparison.Ordinal);
        Assert.Contains(".Shown(\"Import of b.csv\")", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_excel_cell_read_on_the_wall_clock_now_reads_its_local_time()
    {
        const string source = """
            using System;
            using Rask.Xlsx;
            namespace Fuel;
            public static class Cells
            {
                public static DateTime Read(Xlsx.Moment cell) => cell.WallClock;
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS1061", source, "Rask.Xlsx");

        Assert.Contains("cell.Local;", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_using_of_an_old_namespace_takes_the_packages_name()
    {
        const string source = """
            using Rask.Background;
            namespace Fuel;
            public sealed record Import(string File) : IJob;
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS0234", source, JobsReferences);

        Assert.Contains("using Rask.Jobs;", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Background", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_using_of_Rask_Printing_takes_the_pdf_packages_name()
    {
        const string source = """
            using Rask.Printing;
            namespace Fuel;
            public static class Refunds { }
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS0234", source, JobsReferences);

        Assert.Contains("using Rask.Pdf;", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Printing", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_using_the_project_imports_everywhere_comes_out()
    {
        const string source = """
            global using Rask.Jobs;
            using Rask.Querying;
            using Rask.Background;
            namespace Fuel;
            public sealed record Import(string File) : IJob;
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAllAsync(new RenamedApiCodeFixProvider(), "CS0234", source, JobsReferences);

        Assert.Contains("global using Rask.Jobs;", fixedSource, StringComparison.Ordinal);
        Assert.Contains("using Rask.Query;", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Background", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_outboxs_test_types_are_named_in_Rask_Outbox()
    {
        const string source = """
            namespace Fuel;
            public static class Outboxes
            {
                public static global::Rask.Cqrs.OutboxFake? None() => null;
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS0234", source, "Rask.Cqrs", "Rask.Outbox");

        Assert.Contains("global::Rask.Outbox.OutboxFake? None()", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_Add_on_a_type_of_the_apps_own_is_left_alone()
    {
        const string source = """
            namespace Fuel;
            public sealed class Queue { public void Enqueue(int n) { } }
            public static class Use
            {
                public static void Put(Queue queue) => queue.Add(1);
            }
            """;

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new RenamedApiCodeFixProvider(), "CS1061", source);

        Assert.False(offered);
    }
}
