using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Testing;

/// <summary>
///     One test's own app: booted from the app's <c>Program.cs</c> the first time the test needs it — its first
///     <c>Accounts.Create&lt;User&gt;(…)</c>, its first <c>Rendered.Visit</c> — with its own database, and shut down when the test ends.
/// </summary>
/// <remarks>
///     Machinery: Rask.Testing's build adds a test-framework hook that calls <see cref="Begin()" /> before every
///     test and <see cref="End" /> after it, so a test writes neither. It is why
///     <c>await Accounts.Create&lt;User&gt;(…); var admin = await User.Where(…).First(); var page = Rendered.Visit("/x").As(admin);</c>
///     works in that order.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class TestRun
{
    private static readonly AsyncLocal<Run?> Open = new();
    private static readonly AsyncLocal<IDisposable?> FixtureBinding = new();
    private static readonly AsyncLocal<Ambient.TokenScope?> TestCancellation = new();

    // How many tests are between their Begin and their End.
    private static int _open;

    internal static Run? Current => Open.Value;

    /// <summary>How many tests run beside this one, by the hook that opens each.</summary>
    internal static int RunningBeside => Volatile.Read(ref _open) - (Open.Value is null ? 0 : 1);

    /// <summary>
    ///     Makes the app's own settings the test process's: its language, the zone of its wall clock and how its database
    ///     keeps moments, as its <c>AddRask(…)</c>, RaskApp or appsettings.json <c>Rask</c> section says them.
    /// </summary>
    /// <remarks>
    ///     Machinery: Rask.Testing's build adds a module initializer that calls it to every test project, so what runs
    ///     before a test begins — theory data, a static field, a fixture — already runs as the app does, on any test
    ///     framework. A setting the app gets wrong fails no load: each test's <see cref="Begin()" /> reports it.
    /// </remarks>
    public static void Load()
    {
        Adopt(global::Rask.Core.AppLanguageAdoption.Adopt);
        Adopt(global::Rask.Core.AppClockAdoption.Adopt);
        Pressed.Record();
    }

    /// <summary>Opens this test's app — not booted until something needs it.</summary>
    public static void Begin()
    {
        // The app's zone and how its database keeps moments, as the app says them, before the test renders or stores one —
        // and its language, so a bare OrderBy in the test orders as the app does.
        global::Rask.Core.AppClockAdoption.Adopt();
        global::Rask.Core.AppLanguageAdoption.UseInThisFlow();

        var run = new Run();
        Open.Value = run;
        Interlocked.Increment(ref _open);

        // The test's static calls (Product.Create, Jobs.Enqueue) resolve through here, so the first one that needs the app boots it.
        _ = Ambient.Enter(run);
    }

    /// <summary>
    ///     Opens this test's app as <see cref="Begin()" /> does, and binds the model surface to the <c>TestDatabase</c> one of
    ///     <paramref name="fixtures" /> — the test class's class and collection fixtures — started, if one did.
    /// </summary>
    /// <remarks>
    ///     A fixture's <c>InitializeAsync</c> runs in a flow of the framework's own, so a database it starts reaches no test
    ///     by itself; bound here, before each test and in the test's own flow, every test of the class reads and writes it —
    ///     beside the fixtures of other classes running in parallel. A fixture that is a <c>TestDatabase</c>, or has one
    ///     as a public property, counts; the first found is bound. A database the test starts itself still wins.
    /// </remarks>
    /// <param name="fixtures">The fixtures the test class was given.</param>
    public static void Begin(IEnumerable<object> fixtures)
    {
        ArgumentNullException.ThrowIfNull(fixtures);
        Begin();
        FixtureBinding.Value = FixtureDatabase.Bind(fixtures);
    }

    /// <summary>
    ///     Opens this test's app as <see cref="Begin(IEnumerable{object})" /> does, and makes <paramref name="cancellation" />
    ///     the test's ambient one — so every Rask call the test makes without a token, <c>await Product.Create("Anvil")</c>,
    ///     <c>Order.Where(…)</c>, <c>TestDatabase.Start()</c>, is cancelled with the test.
    /// </summary>
    /// <remarks>
    ///     The xUnit v3 hook passes <c>TestContext.Current.CancellationToken</c>. A token the test passes itself still
    ///     wins, and a render still sets the test's aside for the lifetimes of what it mounts.
    /// </remarks>
    /// <param name="fixtures">The fixtures the test class was given.</param>
    /// <param name="cancellation">The test's cancellation: the run was aborted, or the test timed out.</param>
    public static void Begin(IEnumerable<object> fixtures, CancellationToken cancellation)
    {
        Begin(fixtures);
        TestCancellation.Value = Ambient.Enter(cancellation);
    }

    /// <summary>Shuts down the app this test booted, if it booted one.</summary>
    public static void End()
    {
        if (TestCancellation.Value is { } cancellation)
        {
            TestCancellation.Value = null;
            cancellation.Dispose();
        }

        if (FixtureBinding.Value is { } binding)
        {
            FixtureBinding.Value = null;
            binding.Dispose();
        }

        if (Open.Value is { } run)
        {
            Open.Value = null;
            run.Dispose();
            if (Interlocked.Decrement(ref _open) == 0)
            {
                PressedRecords.Save();
            }
        }
    }

    // One adoption as the test assembly loads. Its failure is kept (the adoption is a Lazy that keeps it) and thrown again
    // by every test's Begin, where it names the setting — never as a type-initialization failure that fails discovery.
    private static void Adopt(Action adoption)
    {
        try
        {
            adoption();
        }
        catch (ArgumentException)
        {
            // An unknown zone or culture, or Local with no zone: each test's Begin reports it.
        }
        catch (InvalidOperationException)
        {
            // Rask:StoredTimes neither Local nor Utc: each test's Begin reports it.
        }
    }

    /// <summary>A test's app, booted on first use; its services are a scope of it, open for the whole test.</summary>
    /// <remarks>
    ///     Ambient for the whole test, but booted only by a call with nothing else to go on — <c>Rendered.Visit</c>, a
    ///     battery's static, a read with no database configured. A lookup with another answer never boots it, and a
    ///     test that configures its own database (<c>TestDatabase.Start(…)</c>) keeps it from booting at all.
    /// </remarks>
    internal sealed class Run : OnDemandServices, IDisposable
    {
        private readonly Lock _gate = new();
        private TestApp.Booted? _booted;
        private IServiceScope? _scope;
        private bool _tried;

        /// <summary>The app's scope, booting the app if it has not; <c>null</c> when the test project references no app.</summary>
        public IServiceProvider? Services
        {
            get
            {
                lock (_gate)
                {
                    if (!_tried)
                    {
                        _tried = true;
                        _booted = TestApp.Boot();
                        Volatile.Write(ref _scope, _booted?.Services.CreateScope());
                    }

                    return _scope?.ServiceProvider;
                }
            }
        }

        internal override IServiceProvider? Started => Volatile.Read(ref _scope)?.ServiceProvider;

        public void Dispose()
        {
            _scope?.Dispose();
            _booted?.Dispose();
        }

        protected override IServiceProvider? StartNow() => Services;
    }
}
