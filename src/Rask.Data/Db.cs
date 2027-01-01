using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>
///     Several reads and writes that hold together or not at all. A single write needs none of this: each is a transaction of its own.
/// </summary>
/// <remarks>
///     <para>
///         Every read and write inside joins, with nothing to pass on. A throw, a refusal too, undoes them all and reaches the caller.
///         So does a job or a mail queued inside: it goes out only when the work is saved. Events are heard after it, and pages read
///         again after it.
///     </para>
///     <para><b>A check that must still be true at the save</b></para>
///     <para>
///         Two people may ask at once, and both may see the last seat free. With <c>IsolationLevel.Serializable</c> one of the two is
///         refused by the database. To hold just the rows you decide by, read them with <c>.ForUpdate()</c>: another writer of those
///         rows waits.
///     </para>
///     <para><b>Two people at one record</b></para>
///     <para>
///         Nothing to write. A save from a page is checked against the version the page showed. When somebody saved in between, it is
///         refused as a <c>Stale</c>, the page reads the record again and says so. Outside a page, hand the version over yourself:
///         <c>Product.Rename(id, version, name)</c>.
///     </para>
///     <para><b>One at a time, on every server</b></para>
///     <para>
///         <c>Db.Lock(name)</c> is for work that is not a write, such as talking to a device. The database keeps the lock until you
///         dispose it, or until the process that holds it ends.
///     </para>
///     <para>
///         A delete from a page is refused once when something the reader sees has changed since; the page shows it, and the next press deletes. A version
///         you pass yourself is asked every time.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Changing two aggregates in one transaction. In development it throws, naming both. Raise an event in the first and let the
///         second <see href="https://rask.sh/docs/guides/outbox/">hear it</see>; what must always change together is one aggregate.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using System.Data;
///
/// public sealed partial record Guest(string Value) : Text(Value, MaxLength: 100);
/// public sealed record ConfirmSeat(BookingId Booking) : IJob;
///
/// public sealed class ConfirmSeatHandler : IJobHandler<ConfirmSeat>
/// {
///     public Task Handle(ConfirmSeat job) => Booking.Confirm(job.Booking);
/// }
///
/// public sealed partial class Booking : Aggregate<BookingId>
/// {
///     public Guest Guest { get; private set; }
///     public bool Confirmed { get; private set; }
///
///     public static Task<Booking> Create(Guest guest) => Create<Booking>(() => new Booking { Guest = guest });
///
///     public void Confirm() => Confirmed = true;
///
///     public static Task Reserve(Guest guest) =>
///         Db.Transaction(async () =>
///         {
///             Conflict.When(await Booking.Count() >= 100, "The evening is sold out.");
///             var booking = await Booking.Create(guest);
///             await Jobs.Enqueue(new ConfirmSeat(booking.Id));
///         }, IsolationLevel.Serializable);
/// }
///     ]]></code>
///     <para>A lock the database keeps:</para>
///     <code><![CDATA[
/// await using (await Db.Lock("till:7").For(2.Minutes))
/// {
///     // Talk to till 7. Nobody else does, on any server.
/// }
///     ]]></code>
/// </example>
/// <page address="transactions" title="Transactions and locks" group="Data" order="10" steps="none" members="Db.Transaction Db.Lock" search="Database transactions and locks in .NET, with EF Core" />
public static partial class Db
{
    private static readonly AsyncLocal<IServiceProvider?> AmbientScope = new();
    private static readonly AsyncLocal<FlowDatabase?> Flow = new();

    // Once, as Rask.Data loads: a facade's call reaches the test database its flow started (Ambient.DatabaseServices).
    // And the pages a test renders are those of the database its flow is bound to (LiveQueries.OfTestDatabase).
    // Each source reads the flow, not a host, so nothing swaps it.
#pragma warning disable CA2255 // a library module initializer is the point: in place before any test starts a database
    [System.Runtime.CompilerServices.ModuleInitializer]
#pragma warning restore CA2255
    internal static void KnowDatabaseServices()
    {
        Ambient.DatabaseServices = static () => Flow.Value?.Services;
        Core.Querying.LiveQueries.OfTestDatabase = static () => Flow.Value?.Queries;
    }

    // What Configure said, for a flow with no work and no test database of its own.
    private static readonly ConfiguredDatabases Configured = new();
    private static int _generation;

    /// <summary>Whether <see cref="Configure(IServiceProvider)" /> (or an overload) has run.</summary>
    public static bool IsOn => Flow.Value?.Write is not null || Configured.Any;

    /// <summary>
    ///     How many times the process-wide model surface has been pointed at a database. Part of the read context's
    ///     model cache key outside a flow's own database — see <see cref="RaskReadDbContext" />.
    /// </summary>
    internal static int Generation => Volatile.Read(ref _generation);

    /// <summary>The database a test started in this flow, or null — see <see cref="BindFlow" />.</summary>
    internal static FlowDatabase? InFlow => Flow.Value;

    /// <summary>
    ///     Points the model surface at <paramref name="write" /> and <paramref name="read" /> for this flow alone — the
    ///     test that started a database, and what it awaits — over the process-wide factory.
    /// </summary>
    /// <remarks>
    ///     What lets tests run side by side, each with a database of its own. The caller must not be an async method:
    ///     a flow's value set inside one is gone again once it returns.
    /// </remarks>
    internal static FlowDatabase BindFlow(Func<DbContext> write, Func<DbContext> read, IServiceProvider? services = null)
    {
        var bound = new FlowDatabase(write, read, Interlocked.Increment(ref _generation), QueriesOf(services), services);
        Flow.Value = bound;
        Ambient.DeclineTestApp();
        return bound;
    }

    /// <summary>
    ///     Points the model surface at the application's <c>DbContext</c> in <paramref name="services" /> — as
    ///     <see cref="Configure(IServiceProvider)" /> does, read side too — for the calling flow alone, until the returned
    ///     binding is disposed.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The form a test uses: <see cref="Configure(IServiceProvider)" /> points the whole process somewhere, so two
    ///         tests configuring it side by side would read and write each other's database. This binds the test that
    ///         calls it and whatever it awaits, and nothing else — <c>using var db = Db.Use(app);</c>.
    ///     </para>
    ///     <para>
    ///         Not async, so it binds the flow of whatever calls it: a test method, or the test class's constructor, whose
    ///         flow xUnit runs the test in. <c>InitializeAsync</c> is async, so a binding made there is gone once it
    ///         returns. Disposing puts back what was bound before.
    ///     </para>
    /// </remarks>
    /// <param name="services">The container <c>AddRaskData&lt;TContext&gt;()</c> registered the context in.</param>
    /// <returns>The binding; dispose it to let go of it.</returns>
    /// <exception cref="InvalidOperationException">No context type was registered by <c>AddRaskData&lt;TContext&gt;()</c>.</exception>
    public static IDisposable Use(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return Enter(new FlowDatabase(BindingIn(services).CreateContext, ReadDb.FactoryIn(services), Interlocked.Increment(ref _generation), QueriesOf(services)));
    }

    /// <summary>
    ///     Points the model surface's write side at <paramref name="factory" /> for the calling flow alone, as
    ///     <see cref="Use(IServiceProvider)" /> does — the read side stays where it was.
    /// </summary>
    /// <param name="factory">The context factory.</param>
    /// <returns>The binding; dispose it to let go of it.</returns>
    public static IDisposable Use<[DynamicallyAccessedMembers(DataTrimming.Context)] TContext>(IDbContextFactory<TContext> factory)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(factory);
        return Use(factory.CreateDbContext);
    }

    /// <summary>
    ///     Points the model surface's write side at <paramref name="createContext" /> — which must return a fresh,
    ///     unshared context on every call — for the calling flow alone, as <see cref="Use(IServiceProvider)" /> does.
    /// </summary>
    /// <param name="createContext">Opens a fresh context.</param>
    /// <returns>The binding; dispose it to let go of it.</returns>
    public static IDisposable Use(Func<DbContext> createContext)
    {
        ArgumentNullException.ThrowIfNull(createContext);
        return Enter(new FlowDatabase(createContext, Flow.Value?.Read, Interlocked.Increment(ref _generation), QueriesInFlow()));
    }

    /// <summary>The read side of this flow pointed at <paramref name="read" />, its write side kept — see <c>ReadDb.Use</c>.</summary>
    internal static IDisposable UseRead(Func<DbContext> read) =>
        Enter(new FlowDatabase(Flow.Value?.Write, read, Interlocked.Increment(ref _generation), QueriesInFlow(), Flow.Value?.Services));

    // The pages reading the database a container holds, and those of a binding that names no container: the ones the flow
    // had before it, else its own.
    private static Core.Querying.LiveQueryTable QueriesOf(IServiceProvider? services)
    {
        if (Core.Querying.LiveQueries.HostTable(services) is not { } queries)
        {
            return new Core.Querying.LiveQueryTable();
        }

        queries.IsLoose = false; // the test's own from here on: what it saves is no other test's
        return queries;
    }

    private static Core.Querying.LiveQueryTable QueriesInFlow() => Flow.Value?.Queries ?? new Core.Querying.LiveQueryTable();

    /// <summary>Binds <paramref name="bound" /> to this flow until the returned binding is disposed — see <c>TestDatabase.Bind</c>.</summary>
    /// <remarks>As <see cref="BindFlow" />: the caller must not be an async method.</remarks>
    internal static IDisposable Enter(FlowDatabase bound) => new FlowBinding(bound);

    /// <summary>
    ///     Forgets the database bound to this flow: a <c>Configure</c> the flow makes after starting one is its say, as
    ///     it was before tests ran side by side.
    /// </summary>
    internal static void LeaveFlow() => Flow.Value = null;

    /// <summary>Forgets <paramref name="bound" /> in this flow, if it is still the one bound there.</summary>
    internal static void UnbindFlow(FlowDatabase bound)
    {
        if (ReferenceEquals(Flow.Value, bound))
        {
            Flow.Value = null;
        }
    }

    /// <summary>
    ///     Points the model surface at the application's <c>DbContext</c>, read off its own
    ///     <see cref="IDbContextFactory{TContext}" /> registration in <paramref name="services" />.
    /// </summary>
    /// <remarks>
    ///     Call once, after the container is built. A Rask app gets this for free from the host; anything
    ///     else calls it beside the rest of its startup:
    ///     <code>
    /// var app = builder.Build();
    /// Db.Configure(app.Services);
    ///     </code>
    ///     The context type is the one named by <c>AddRaskData&lt;TContext&gt;()</c>; without that call
    ///     this throws rather than guessing between two databases.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     No context type was registered by <c>AddRaskData&lt;TContext&gt;()</c>.
    /// </exception>
    public static void Configure(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var binding = BindingIn(services);
        var root = services.GetRequiredService<DatabaseRoot>();
        Configured.Use(root, binding.CreateContext);
        root.OnGone(static () => Interlocked.Increment(ref _generation));
        LeaveFlow();
        Interlocked.Increment(ref _generation);
        Ambient.DeclineTestApp();

        // Both halves from one call. Forgetting the read side would not fail here — it would fail at the
        // first Product.Where(…) in some page, which is the worst place to learn about a line of startup you
        // did not write. ReadDb resolves its factory lazily, so an app with no read context registered pays
        // nothing and still gets a message that names what to register.
        ReadDb.Configure(services);
    }

    /// <summary>Points the model surface at <paramref name="factory" />.</summary>
    /// <remarks>
    ///     The direct form, for a test or a console app that has a factory in hand and no container worth
    ///     building. <c>Db.Configure(services)</c> is the one an application uses.
    /// </remarks>
    public static void Configure<[DynamicallyAccessedMembers(DataTrimming.Context)] TContext>(IDbContextFactory<TContext> factory)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(factory);
        Configured.Use(factory.CreateDbContext);
        LeaveFlow();
        Interlocked.Increment(ref _generation);
        Ambient.DeclineTestApp();
    }

    /// <summary>
    ///     Points the model surface at <paramref name="createContext" />, which must return a fresh,
    ///     unshared context on every call.
    /// </summary>
    /// <remarks>
    ///     Each call owns and disposes whatever this returns, so handing back the same instance twice
    ///     would let one read dispose another's context.
    /// </remarks>
    public static void Configure(Func<DbContext> createContext)
    {
        ArgumentNullException.ThrowIfNull(createContext);
        Configured.Use(createContext);
        LeaveFlow();
        Interlocked.Increment(ref _generation);
        Ambient.DeclineTestApp();
    }

    /// <summary>Forgets the configured factory, on both halves. Test seam.</summary>
    /// <remarks>
    ///     Only a test suite that configures the database differently per class needs this; an
    ///     application configures it once at startup and never unconfigures it.
    /// </remarks>
    public static void Reset()
    {
        Configured.Reset();
        Interlocked.Increment(ref _generation);
        ReadDb.Reset();
    }

    /// <summary>Forgets the configured factory, as <see cref="Reset" /> does, if it is still <paramref name="factory" />.</summary>
    internal static void ResetIf(Func<DbContext> factory)
    {
        if (Configured.Forget(factory))
        {
            Interlocked.Increment(ref _generation);
        }
    }

    /// <summary>
    ///     Builds every context from <paramref name="scope" /> until the returned scope is disposed.
    /// </summary>
    /// <param name="scope">The service scope to resolve the context factory from.</param>
    /// <returns>A scope that restores the previous binding.</returns>
    /// <remarks>
    ///     <para>
    ///         A Rask read is a static call — <c>Product.Where(…)</c> — so it runs outside any DI scope
    ///         and normally builds its context from the factory <see cref="Configure(IServiceProvider)" />
    ///         captured once at startup. That is the right default and stays the fallback.
    ///     </para>
    ///     <para>
    ///         It is not enough when the context needs something <b>scoped</b> to answer correctly — the
    ///         signed-in principal, and through it the tenant. The host opens this around the work of a live
    ///         session and around every HTTP request, whose <c>IServiceScope</c> already holds the
    ///         <see cref="IPrincipalSource" /> for that user, and every read inside then builds its context from
    ///         the same scope the user belongs to — and <see cref="Current" /> answers from it.
    ///     </para>
    ///     <para>
    ///         Additive on purpose: with no ambient scope open, nothing about how a context is built changes.
    ///     </para>
    /// </remarks>
    public static IDisposable UseScope(IServiceProvider scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return new ScopeBinding(scope);
    }

    /// <summary>
    ///     <see cref="UseScope" /> as the host opens it — around an HTTP request, around a live session's work —
    ///     which also asks the application's tenant resolver there and then.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The resolver is asked once per scope and the answer kept (<see cref="ResolvedTenant" />), so this
    ///         costs a lookup after the first call. Asking EARLY is the point: a live session's scope outlives
    ///         the request that opened it, and the first work it does — its initial render — is the moment the
    ///         request the resolver wants to read is certainly still there.
    ///     </para>
    ///     <para>
    ///         Internal, and not what <see cref="UseScope" /> does for everybody: a background job opens a scope
    ///         too, runs in the tenant its row recorded, and must not have a resolver written for requests
    ///         called — and possibly fail — on its behalf.
    ///     </para>
    /// </remarks>
    internal static IDisposable OpenScope(IServiceProvider scope)
    {
        var binding = UseScope(scope);

        try
        {
            ResolvedTenant.Capture(scope);
            return binding;
        }
        catch
        {
            binding.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     <see cref="UseScope" /> as background work opens it — a job, an outbox handler, a mail — which also runs in the
    ///     app's own culture (<see cref="global::Rask.Core.Globalization.RaskCulture.App" />): it has no visitor, so a bare
    ///     <c>OrderBy</c>, a <c>{price:C}</c> and a text it writes are in the app's language, whatever flow enqueued it.
    /// </summary>
    /// <param name="scope">The work's own service scope.</param>
    internal static IDisposable UseBackgroundScope(IServiceProvider scope)
    {
        var binding = UseScope(scope);
        return new BackgroundScope(binding, global::Rask.Core.Globalization.RaskCultureScope.PushApp());
    }

    /// <summary>The scope <see cref="UseScope" /> opened — the live session's — or null outside one.</summary>
    internal static IServiceProvider? ScopeServices => AmbientScope.Value;

    /// <summary>
    ///     The signed-in principal, read from the scope <see cref="UseScope" /> opened, or null.
    /// </summary>
    /// <remarks>
    ///     Resolved per call rather than captured, because the scope is the session's and the principal in it
    ///     changes — a sign-in, a sign-out, an admin switching tenant.
    /// </remarks>
    internal static ClaimsPrincipal? PrincipalFromScope() => PrincipalIn(AmbientScope.Value);

    /// <summary>The signed-in principal <paramref name="scope" /> holds, or null — unless <c>Current.UsePrincipal</c> named one.</summary>
    /// <remarks>
    ///     With no scope open, a test's own database answers: its services hold who <c>await User.SignIn(name, password)</c>
    ///     signed in (Rask.Auth's TestDatabase battery), which an awaited call could not leave in the test's flow itself.
    /// </remarks>
    internal static ClaimsPrincipal? PrincipalIn(IServiceProvider? scope) =>
        CurrentUser.ExplicitPrincipal ?? (scope ?? Flow.Value?.Services)?.GetService<IPrincipalSource>()?.Current;

    /// <summary>Whether <see cref="CreateContext" /> has anything to build a context from.</summary>
    internal static bool HasContext =>
        Flow.Value?.Write is not null ||
        Configured.Any ||
        (AmbientScope.Value ?? Ambient.Services)?.GetService<AmbientContextBinding>() is not null;

    /// <summary>
    ///     A fresh context the caller owns and disposes — enlisted in the <see cref="Transaction(Func{Task}, System.Data.IsolationLevel?, CancellationToken)" />
    ///     in progress, when there is one.
    /// </summary>
    /// <exception cref="InvalidOperationException">The model surface has not been configured.</exception>
    internal static DbContext CreateContext() =>
        AmbientTransaction.Join(CreateOwnContext());

    /// <summary>A fresh context on a connection of its own, whatever transaction is in progress.</summary>
    /// <exception cref="InvalidOperationException">The model surface has not been configured.</exception>
    internal static DbContext CreateOwnContext()
    {
        // The ambient scope wins when one is open, because it is the only thing that can build a context
        // carrying the current user — and therefore the current tenant.
        if ((AmbientScope.Value ?? Ambient.Needed) is { } scope &&
            scope.GetService<AmbientContextBinding>() is { } scoped)
        {
            return scoped.CreateContext();
        }

        return (Flow.Value?.Write ?? Configured.Current ?? throw new InvalidOperationException(Configured.IsTorn
            ? SeveralApps
            : "The model database has not been configured. A Rask app gets this from the host; elsewhere " +
            "call `Db.Configure(app.Services)` once after building the container, having registered the " +
            "context with `services.AddRaskData<AppDbContext>()`. In a test, a TestDatabase (or Db.Use) binds the " +
            "test that starts it and never the process: start it in the test or its constructor, not inside an async " +
            "helper, whose binding ends when it returns — or bind it where it is read, `using var bound = database.Bind();`."))();
    }

    /// <summary>What a call outside any work is told when several apps run and it belongs to none.</summary>
    internal const string SeveralApps =
        "A model was read or written outside any work while several apps run in this process, each with a database, and nothing "
        + "says which of them it belongs to. Do it in the app's own work (an endpoint, a job, a scope of its services), or in a "
        + "test bind the app's database to it: `using var db = Db.Use(app.Services);`.";

    private static AmbientContextBinding BindingIn(IServiceProvider services) =>
        services.GetService<AmbientContextBinding>()
        ?? throw new InvalidOperationException(
            "No DbContext is bound to the model surface. Register one with " +
            "`services.AddRaskData<AppDbContext>()` (the generic overload names the context; " +
            "the non-generic AddRaskData() only registers the interceptors), or call " +
            "Db.Configure(IDbContextFactory<AppDbContext>) with the factory directly.");

    // Binds a database to the flow that made it, and puts back what was bound before once disposed — if it is still the
    // one bound there, so a binding disposed out of order never unbinds a later one.
    private sealed class FlowBinding : IDisposable
    {
        private readonly FlowDatabase _bound;
        private readonly FlowDatabase? _previous;

        internal FlowBinding(FlowDatabase bound)
        {
            _bound = bound;
            _previous = Flow.Value;
            Flow.Value = bound;
            Ambient.DeclineTestApp();
        }

        public void Dispose()
        {
            if (ReferenceEquals(Flow.Value, _bound))
            {
                Flow.Value = _previous;
            }
        }
    }

    // The culture is pushed after the scope is bound, and so popped before it is unbound.
    private sealed class BackgroundScope(IDisposable binding, IDisposable culture) : IDisposable
    {
        public void Dispose()
        {
            culture.Dispose();
            binding.Dispose();
        }
    }

    private sealed class ScopeBinding : IDisposable
    {
        private readonly IServiceProvider? _previous;
        private readonly Ambient.ServicesScope _ambient;
        private bool _disposed;

        internal ScopeBinding(IServiceProvider scope)
        {
            _previous = AmbientScope.Value;
            AmbientScope.Value = scope;

            // The same scope, for the batteries' static calls (`Cache.Remember`, `Jobs.Enqueue`).
            _ambient = Ambient.Enter(scope);
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _ambient.Dispose();
                AmbientScope.Value = _previous;
            }
        }
    }

    /// <summary>A test's database, bound to the flow that started it.</summary>
    /// <param name="Write">Opens a write context on it; null leaves the write side to the process-wide factory.</param>
    /// <param name="Read">Opens a read context on it; null leaves the read side to the process-wide factory.</param>
    /// <param name="ReadModelKey">Its own generation: what keys its read model when it has no write side of its own.</param>
    /// <param name="Queries">The queries of the pages the flow renders: a save in it reads them again, and no other test's.</param>
    /// <param name="Services">
    ///     The services its saves publish through — the app a host-less test has, which a fake's <c>Run()</c> reaches.
    /// </param>
    internal sealed record FlowDatabase(
        Func<DbContext>? Write, Func<DbContext>? Read, int ReadModelKey, Core.Querying.LiveQueryTable Queries, IServiceProvider? Services = null)
    {
        private object? _readModelIdentity;

        /// <summary>
        ///     What its read model is cached by: the write model that read model mirrors — so every test on one model
        ///     shares one read model, built once, rather than each building its own under EF Core's model lock — or, with
        ///     no write side of its own, its generation.
        /// </summary>
        /// <remarks>Asked from two threads at once, both find the same model; either answer is kept.</remarks>
        internal object ReadModelIdentity => _readModelIdentity ??= WriteModel() ?? (object)ReadModelKey;

        private IModel? WriteModel()
        {
            if (Write is null)
            {
                return null;
            }

            using var context = Write();
            return context.Model;
        }
    }
}
