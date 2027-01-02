using System.Diagnostics.Tracing;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Rask.Benchmarks.Infrastructure;
using Rask.Core.Forms;
using Rask.Server;

namespace Rask.Benchmarks;

/// <summary>
///     Which types a live update, or a page request, allocates — the question <c>Allocated</c> raises and
///     cannot answer.
/// </summary>
/// <remarks>
///     Drives the page <see cref="LiveSessionSendBenchmarks" /> measures and histograms the runtime's
///     allocation ticks, which fire about once per 100 KB allocated and name the type that crossed the line.
///     A share here is a share of bytes, so it reads straight against the benchmark's number.
/// </remarks>
internal static class AllocationProfileReport
{
    private const int LiveUpdates = 200_000;
    private const int PageRequests = 20_000;

    public static int Run(string[] args)
    {
        if (args.Contains("--check", StringComparer.Ordinal))
        {
            // A started app each, in a process of its own (StartedHostUpdates).
            if (args.Contains("host", StringComparer.Ordinal))
            {
                return StartedHostUpdates.CheckWithNoLanguage();
            }

            if (args.Contains("languages", StringComparer.Ordinal))
            {
                return StartedHostUpdates.CheckWithLanguages();
            }

            // All run, so one going red never hides another.
            return CheckLiveUpdate() | CheckTypedIdRead() | TenantReadGuardBenchmarks.Check() | RowCallbacksBenchmarks.Check()
                | FieldLeftBenchmarks.Check();
        }

        if (args.Length > 1 && string.Equals(args[1], "page", StringComparison.Ordinal))
        {
            return ProfilePageRequest();
        }

        return ProfileLiveUpdate(args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 20);
    }

    private static int ProfileLiveUpdate(int rows)
    {
        var services = SessionHarness.NewHost();
        var store = services.GetRequiredService<LiveSessionStore>();
        var handle = SessionHarness.Create(store, rows, connected: true);
        SessionHarness.Drive(handle.Session, handle.App, 2_000);

        Profile($"{rows} rows, live update", LiveUpdates, () => SessionHarness.Drive(handle.Session, handle.App, LiveUpdates));

        SessionHarness.Remove(store, handle);
        services.DisposeAsync().AsTask().GetAwaiter().GetResult();
        return 0;
    }

    // The gate: a live update of the 20-row page may not allocate more than the committed budget allows.
    // Bytes, not time, so a shared runner answers the same as a quiet machine. The budget is the count
    // with tiered compilation off (scripts/run-benchmarks-local.sh sets DOTNET_TieredCompilation=0 and
    // DOTNET_TieredPGO=0 on this process): tiered, the measured window straddles a re-compile and the
    // count wanders, by a few dozen bytes with PGO and by one on a busy machine without it.
    private static int CheckLiveUpdate()
    {
        var services = SessionHarness.NewHost();
        var red = CheckUpdate("LiveUpdate20Rows", services);
        services.DisposeAsync().AsTask().GetAwaiter().GetResult();
        return red;
    }

    /// <summary>Holds a live update of the 20-row page in <paramref name="services" />' app to the budget <paramref name="row" /> names.</summary>
    internal static int CheckUpdate(string row, IServiceProvider services, Action<LiveSession>? open = null)
    {
        const int rows = 20;
        const int updates = 20_000;
        var budget = long.Parse(
            File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Baselines", "allocation-budget.csv"))
                .First(line => line.StartsWith(row + ",", StringComparison.Ordinal))
                .Split(',')[1],
            CultureInfo.InvariantCulture);

        var store = services.GetRequiredService<LiveSessionStore>();
        var handle = SessionHarness.Create(store, rows, connected: true);
        open?.Invoke(handle.Session);
        var each = 0L;

        // On a flow of its own, as a socket's is: nothing the page's first request wrote into its flow (a culture) is in it.
        var socket = new Thread(() =>
        {
            SessionHarness.Drive(handle.Session, handle.App, 2_000);
            var before = GC.GetAllocatedBytesForCurrentThread();
            SessionHarness.Drive(handle.Session, handle.App, updates);
            each = (GC.GetAllocatedBytesForCurrentThread() - before) / updates;
        });
        socket.UnsafeStart();
        socket.Join();
        SessionHarness.Remove(store, handle);

        var ok = each <= budget;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  {row,-26}{each,6} B per update (budget {budget} B, exact)  [{(ok ? "ok" : "REGRESSION")}]"));
        if (each < budget)
        {
            Console.WriteLine("  An improvement: lower the budget in Baselines/allocation-budget.csv to keep it.");
        }

        if (!string.Equals(Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"), "0", StringComparison.Ordinal))
        {
            Console.WriteLine("  Tiered compilation is on, so this count wanders from run to run. The budget is the exact count with DOTNET_TieredCompilation=0 DOTNET_TieredPGO=0.");
        }

        return ok ? 0 : 1;
    }

    // The second gate: what a bound control's read of a typed id costs ON TOP of the plain property read it was before a
    // typed id at its default could read as unset (ExpressionAccessor.Accessor.Getter, every render of every bound
    // control). Both reads box the id they return; the unset check itself must add nothing.
    private static int CheckTypedIdRead()
    {
        const int reads = 100_000;
        var budget = long.Parse(
            File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Baselines", "allocation-budget.csv"))
                .First(line => line.StartsWith("TypedIdReadOverPlainRead,", StringComparison.Ordinal))
                .Split(',')[1],
            CultureInfo.InvariantCulture);

        var model = new TypedIdModel();
        var accessor = ExpressionAccessor.Parse(() => model.Company);
        var unset = ExpressionAccessor.Parse(() => model.Unset);
        for (var i = 0; i < 1_000; i++)
        {
            _ = accessor.Getter();
            _ = unset.Getter();
            _ = accessor.Property.GetValue(accessor.Target);
        }

        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < reads; i++)
        {
            _ = accessor.Property.GetValue(accessor.Target);
        }

        var plain = GC.GetAllocatedBytesForCurrentThread() - start;
        start = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < reads; i++)
        {
            _ = accessor.Getter();
        }

        var getter = GC.GetAllocatedBytesForCurrentThread() - start;
        start = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < reads; i++)
        {
            _ = unset.Getter();
        }

        var unsetGetter = GC.GetAllocatedBytesForCurrentThread() - start;
        var each = Math.Max(getter, unsetGetter) / reads - plain / reads;
        var ok = each <= budget;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  TypedIdReadOverPlainRead {each,4} B per read over the plain read ({plain / reads} B; budget {budget} B)  [{(ok ? "ok" : "REGRESSION")}]"));
        return ok ? 0 : 1;
    }

    private sealed class TypedIdModel
    {
        public GateCompanyId Company { get; set; } = new(7);

        public GateCompanyId Unset { get; set; }
    }

    // The page PageRequestBenchmarks measures, through the same in-memory host.
    private static int ProfilePageRequest()
    {
        var page = new PageRequestBenchmarks();
        page.Setup();
        for (var i = 0; i < 500; i++)
        {
            page.GetPage().GetAwaiter().GetResult();
        }

        Profile("page request", PageRequests, () =>
        {
            for (var i = 0; i < PageRequests; i++)
            {
                page.GetPage().GetAwaiter().GetResult();
            }
        });

        page.Cleanup();
        return 0;
    }

    private static void Profile(string what, int iterations, Action run)
    {
        var before = GC.GetTotalAllocatedBytes(precise: true);
        using var ticks = new AllocationTicks();
        run();
        var each = (GC.GetTotalAllocatedBytes(precise: true) - before) / iterations;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"# {what}: {each} B each"));
        ticks.Print(each);
    }

    private sealed class AllocationTicks : EventListener
    {
        private const EventKeywords Gc = (EventKeywords)0x1;
        private readonly Dictionary<string, int> _byType = new(StringComparer.Ordinal);

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (string.Equals(eventSource.Name, "Microsoft-Windows-DotNETRuntime", StringComparison.Ordinal))
            {
                EnableEvents(eventSource, EventLevel.Verbose, Gc);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (eventData.EventName?.StartsWith("GCAllocationTick", StringComparison.Ordinal) != true
                || eventData.PayloadNames is not { } names || eventData.Payload is not { } payload)
            {
                return;
            }

            var type = payload[names.IndexOf("TypeName")] as string ?? "?";
            lock (_byType)
            {
                _byType[type] = _byType.GetValueOrDefault(type) + 1;
            }
        }

        public void Print(long perUpdate)
        {
            lock (_byType)
            {
                var total = _byType.Values.Sum();
                foreach (var (type, count) in _byType.OrderByDescending(pair => pair.Value).Take(25))
                {
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"{100.0 * count / total,5:F1}%  ~{perUpdate * count / total,5} B  {type}"));
                }
            }
        }
    }
}

/// <summary>A typed id, as an app declares one: what <see cref="AllocationProfileReport" /> reads through a bound control.</summary>
/// <param name="Value">The number the store gave it.</param>
public readonly record struct GateCompanyId(int Value);
