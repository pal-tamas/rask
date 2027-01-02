using System.Globalization;
using BenchmarkDotNet.Attributes;
using Rask.Core;
using Rask.Core.Live;
using Rask.Testing;

#pragma warning disable RASK014 // a benchmark owns the root it re-renders; there is no parent to build it

namespace Rask.Benchmarks;

using static Rask.Markup;

// A list read again whose rows changed only in what their row menus' deletes close over — the row's version — so nothing
// drawn differs and every row's menu keeps the render it has: what a render of that list allocates while each menu
// still has to run the delete of the row as it was read last.
[MemoryDiagnoser]
public partial class RowCallbacksBenchmarks : ComponentTest
{
    private const int Rows = 20;

    private SessionRenderCache _cache;
    private RowCallbacksPage _page;

    [GlobalSetup]
    public void Setup()
    {
        _cache = new SessionRenderCache();
        _page = RowCallbacksPage.RowCount(Rows);
        Read();
    }

    [Benchmark]
    public void Read() => Read(_cache, _page);

    /// <summary>The gate: a read of the list may allocate no more than its line in Baselines/allocation-budget.csv.</summary>
    internal static int Check()
    {
        const int reads = 5_000;
        var budget = long.Parse(
            File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Baselines", "allocation-budget.csv"))
                .First(line => line.StartsWith("RowCallbacks20Rows,", StringComparison.Ordinal))
                .Split(',')[1],
            CultureInfo.InvariantCulture);

        using var cache = new SessionRenderCache();
        var page = new RowCallbacksPage { RowCount = Rows };
        for (var i = 0; i < 500; i++)
        {
            Read(cache, page);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < reads; i++)
        {
            Read(cache, page);
        }

        var each = (GC.GetAllocatedBytesForCurrentThread() - before) / reads;
        var ok = each <= budget;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  RowCallbacks20Rows     {each,6} B per read (budget {budget} B)  [{(ok ? "ok" : "REGRESSION")}]"));
        return ok ? 0 : 1;
    }

    private static void Read(SessionRenderCache cache, RowCallbacksPage page)
    {
        page.Version++;
        string html;
        using (FrameSinkScope.Push(cache.PrepareCurrentBuffer()))
        {
            html = page.RenderAsLiveRoot();
        }

        cache.TryComputeDiff([], out _, html);
        page.HandlersSent();
    }
}

/// <summary>The list <see cref="RowCallbacksBenchmarks" /> reads again and again.</summary>
public sealed partial class RowCallbacksPage : Component
{
    /// <summary>The version every row was read at last.</summary>
    public int Version;

    /// <summary>The version the last delete was asked at.</summary>
    public int Deleted;

    // Non-nullable, no initializer → a required factory parameter (RASK001).
    public int RowCount { get; set; }

    protected override Component? Render() =>
    [
        Doctype,
        Html[
            Head,
            Body[
                Ui.Table[
                    Ui.TableBody[Enumerable.Range(0, RowCount).Select(id =>
                    {
                        var version = Version;
                        return (Component)Ui.TableRow.Key(id)[
                            Ui.TableCell["Supplier"],
                            Ui.TableCell[Ui.DropdownMenu[
                                Ui.DropdownMenuTrigger[Ui.Button.Ghost["…"]],
                                Ui.DropdownMenuContent[Ui.DropdownMenuItem.Key("remove").Confirm("Delete it?").OnClick(() => Deleted = version)["Delete"]]]]
                        ];
                    })]
                ]
            ]
        ]
    ];
}
