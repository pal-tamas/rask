using System.Diagnostics;
using System.Globalization;
using BenchmarkDotNet.Attributes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Rask.Data;

namespace Rask.Benchmarks;

// What the tenant read guard adds to a read of a tenant's rows: one Guid comparison per row and a check of the command,
// against the same read through a materialization interceptor that does nothing — the cost EF Core's interceptor path has
// in every Rask context already, so the difference is the guard's alone.
[MemoryDiagnoser]
public class TenantReadGuardBenchmarks
{
    private const int Rows = 1000;
    private static readonly Guid Shop = Guid.NewGuid();

    private SqliteConnection _connection;
    private DbContextOptions<GuardedRowsContext> _unguarded;
    private DbContextOptions<GuardedRowsContext> _guarded;

    [GlobalSetup]
    public void Setup()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _unguarded = Options(NoGuardInterceptor.Instance);
        _guarded = Options(GuardInterceptor.Instance);

        using var inShop = TenantInFlight.Use(Shop);
        using var db = new GuardedRowsContext(_unguarded);
        db.Database.EnsureCreated();
        db.AddRange(Enumerable.Range(0, Rows).Select(static i => GuardedRow.Of("row " + i)));
        db.SaveChanges();
    }

    [GlobalCleanup]
    public void Cleanup() => _connection.Dispose();

    [Benchmark(Baseline = true)]
    public int Unguarded() => Read(_unguarded);

    [Benchmark]
    public int Guarded() => Read(_guarded);

    [Benchmark]
    public int UnguardedProjection() => Project(_unguarded);

    [Benchmark]
    public int GuardedProjection() => Project(_guarded);

    /// <summary>
    ///     The allocation gate: bytes per row the guard adds to an untracked read of a tenant's rows (budget in
    ///     Baselines/allocation-budget.csv), and the time it adds, printed for the record — a runner's clock gates nothing.
    /// </summary>
    internal static int Check()
    {
        const int reads = 200;
        var budget = long.Parse(
            File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Baselines", "allocation-budget.csv"))
                .First(line => line.StartsWith("TenantGuardRowOverUnguarded,", StringComparison.Ordinal))
                .Split(',')[1],
            CultureInfo.InvariantCulture);

        var bench = new TenantReadGuardBenchmarks();
        bench.Setup();
        using var inShop = TenantInFlight.Use(Shop);
        for (var i = 0; i < 50; i++)
        {
            bench.Unguarded();
            bench.Guarded();
        }

        var (plainBytes, plainTime) = Measure(bench.Unguarded, reads);
        var (guardedBytes, guardedTime) = Measure(bench.Guarded, reads);
        var (plainProjectionTime, guardedProjectionTime) = (Measure(bench.UnguardedProjection, reads).Time, Measure(bench.GuardedProjection, reads).Time);
        bench.Cleanup();

        var each = Math.Max(0, (guardedBytes - plainBytes) / ((long)reads * Rows));
        var ok = each <= budget;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  TenantGuardRowOverUnguarded {each,3} B per row over the unguarded read ({plainBytes / reads / Rows} B a row; budget {budget} B)  [{(ok ? "ok" : "REGRESSION")}]"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  TenantGuard time (for the record): {Rows} rows untracked {plainTime.TotalMicroseconds / reads:F0} µs → {guardedTime.TotalMicroseconds / reads:F0} µs " +
            $"({(guardedTime - plainTime).TotalNanoseconds / reads / Rows:F1} ns a row); projection {plainProjectionTime.TotalMicroseconds / reads:F0} µs → {guardedProjectionTime.TotalMicroseconds / reads:F0} µs"));
        return ok ? 0 : 1;
    }

    private static (long Bytes, TimeSpan Time) Measure(Func<int> read, int reads)
    {
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < reads; i++)
        {
            read();
        }

        return (GC.GetAllocatedBytesForCurrentThread() - bytes, clock.Elapsed);
    }

    private static int Read(DbContextOptions<GuardedRowsContext> options)
    {
        using var inShop = TenantInFlight.Use(Shop);
        using var db = new GuardedRowsContext(options);
        return db.Set<GuardedRow>().AsNoTracking().ToList().Count;
    }

    private static int Project(DbContextOptions<GuardedRowsContext> options)
    {
        using var inShop = TenantInFlight.Use(Shop);
        using var db = new GuardedRowsContext(options);
        return db.Set<GuardedRow>().Select(static r => r.Note).ToList().Count;
    }

    private DbContextOptions<GuardedRowsContext> Options(params IInterceptor[] interceptors) =>
        new DbContextOptionsBuilder<GuardedRowsContext>().UseSqlite(_connection).AddInterceptors(interceptors).Options;
}

// The guard as Rask's contexts call it, on its own.
internal sealed class GuardInterceptor : DbCommandInterceptor, IMaterializationInterceptor, IQueryExpressionInterceptor
{
    internal static readonly GuardInterceptor Instance = new();

    public override InterceptionResult<System.Data.Common.DbDataReader> ReaderExecuting(
        System.Data.Common.DbCommand command, CommandEventData eventData, InterceptionResult<System.Data.Common.DbDataReader> result)
    {
        TenantReadGuard.Expect(command, eventData);
        return result;
    }

    public InterceptionResult<object> CreatingInstance(MaterializationInterceptionData materializationData, InterceptionResult<object> result)
    {
        TenantReadGuard.Check(materializationData);
        return result;
    }

    public System.Linq.Expressions.Expression QueryCompilationStarting(System.Linq.Expressions.Expression queryExpression, QueryExpressionEventData eventData) =>
        TenantReadGuard.Mark(queryExpression);
}

// The same interceptor path, doing nothing.
internal sealed class NoGuardInterceptor : DbCommandInterceptor, IMaterializationInterceptor, IQueryExpressionInterceptor
{
    internal static readonly NoGuardInterceptor Instance = new();

    public InterceptionResult<object> CreatingInstance(MaterializationInterceptionData materializationData, InterceptionResult<object> result) => result;

    public System.Linq.Expressions.Expression QueryCompilationStarting(System.Linq.Expressions.Expression queryExpression, QueryExpressionEventData eventData) =>
        queryExpression;
}

public sealed class GuardedShop : Aggregate<Guid>
{
    private GuardedShop() { }
}

public sealed class GuardedRow : Aggregate<long>, IBelongsTo<GuardedShop>
{
    private GuardedRow() { }

    public string Note { get; private set; } = "";

    public static GuardedRow Of(string note) => new() { Note = note };
}

public sealed class GuardedRowsContext(DbContextOptions<GuardedRowsContext> options) : DbContext(options), ITenantScoped
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GuardedRow>();
        modelBuilder.ApplyRaskConventions(this);
    }
}
