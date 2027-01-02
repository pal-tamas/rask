using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>
/// Where the read faces get their database: the same one the aggregates are written to, opened through a
/// context of their own.
/// </summary>
/// <remarks>
/// <para>
/// The read faces cannot live in the write context. Two entity types may not map one table unless they are a
/// table-splitting pair, and a read face is deliberately not related to its aggregate — so they get their own
/// context, which holds no aggregates and therefore has nothing to track, change or save.
/// </para>
/// <para>
/// It is registered from the same configuration the write context is, so there is one database to configure
/// and one place that says where it is. An app that points its own context somewhere else entirely can say so
/// with <see cref="Configure(Func{RaskReadDbContext})" />.
/// </para>
/// </remarks>
public static class ReadDb
{
    // What IdentityFor answers before anything is configured: one source, so one identity.
    private static readonly object Unconfigured = new();

    private static readonly ConfiguredDatabases Configured = new();

    /// <summary>Whether the read side has been pointed at a database.</summary>
    public static bool IsOn => Db.InFlow?.Read is not null || Configured.Any;

    /// <summary>Points the read faces at the read context the host registered.</summary>
    /// <remarks>
    ///     <para>
    ///         Called once after the container is built, beside <see cref="Db.Configure(IServiceProvider)" />.
    ///     </para>
    ///     <para>
    ///         <b>The factory is resolved on first use, not here.</b> Resolving an
    ///         <see cref="IDbContextFactory{TContext}" /> builds its options, which is where a provider reads
    ///         the connection string — so resolving it at startup would fail the BOOT of an app that has no
    ///         database configured and never reads one, and it would fail from a line the app did not write.
    ///         Deferring it is also what <see cref="Db" /> does, through its own binding.
    ///     </para>
    /// </remarks>
    public static void Configure(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.GetService<DatabaseRoot>() is { } root)
        {
            Configured.Use(root, FactoryIn(services));
            return;
        }

        Configured.Use(FactoryIn(services));
    }

    /// <summary>Points the read faces at <paramref name="createContext" />, which returns a fresh context each call.</summary>
    /// <remarks>The direct form, for a test, or for an app whose read side is a different database entirely.</remarks>
    public static void Configure(Func<RaskReadDbContext> createContext)
    {
        ArgumentNullException.ThrowIfNull(createContext);
        Configured.Use(createContext);
        Db.LeaveFlow();
        Ambient.DeclineTestApp();
    }

    /// <summary>
    ///     Points the read faces at <paramref name="createContext" /> for the calling flow alone, until the returned binding
    ///     is disposed — the form a test uses, as <see cref="Db.Use(IServiceProvider)" /> is for both halves.
    /// </summary>
    /// <remarks>Not async, so it binds the flow of whatever calls it; the write side stays where it was.</remarks>
    /// <param name="createContext">Opens a fresh read context.</param>
    /// <returns>The binding; dispose it to let go of it.</returns>
    public static IDisposable Use(Func<RaskReadDbContext> createContext)
    {
        ArgumentNullException.ThrowIfNull(createContext);
        return Db.UseRead(createContext);
    }

    /// <summary>Forgets the configured factory. Test seam, like <see cref="Db.Reset" />.</summary>
    public static void Reset() => Configured.Reset();

    /// <summary>Forgets the configured factory if it is still <paramref name="factory" /> — a test database letting go of its own.</summary>
    internal static void ResetIf(Func<RaskReadDbContext> factory) => Configured.Forget(factory);

    /// <summary>
    ///     Opens a read context from the factory <paramref name="services" /> registered — resolved at the first open, not
    ///     here (see <see cref="Configure(IServiceProvider)" />).
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "IDbContextFactory<RaskReadDbContext> keeps the context's constructors, which carry EF Core's "
                        + "own [RequiresUnreferencedCode]. Nothing is constructed here unless the app registered that "
                        + "factory, and the registration (AddDbContextFactory<RaskReadDbContext>) already reports EF's "
                        + "IL2026 to the app — the same warning, at the line that chose EF.")]
    internal static Func<DbContext> FactoryIn(IServiceProvider services) =>
        () => (services.GetService<IDbContextFactory<RaskReadDbContext>>()
               ?? throw new InvalidOperationException(
                   "No read context is registered, so the generated read faces have nothing to open. "
                   + "A Rask host registers it beside the application's own context; elsewhere call "
                   + "services.AddDbContextFactory<RaskReadDbContext>((sp, o) => o.UseRaskDatabase(sp))."))
            .CreateDbContext();

    /// <summary>
    ///     A fresh context for whichever side <typeparamref name="TEntity" /> belongs to.
    /// </summary>
    /// <remarks>
    ///     The one place the two halves meet. <see cref="ModelQuery{TEntity}" /> and the queryable behind
    ///     <c>AsQueryable()</c> are the same machinery for both, so they ask here rather than each knowing
    ///     which database to open: a read face opens the read context, an aggregate the write one.
    /// </remarks>
    internal static DbContext OpenFor<TEntity>() => Side<TEntity>.IsRead ? CreateContext() : Db.CreateContext();

    /// <summary>
    ///     A fresh read context the caller owns and disposes — enlisted in the <c>Db.Transaction</c> in progress, when
    ///     there is one, so a check and the write it guards see the same rows.
    /// </summary>
    /// <exception cref="InvalidOperationException">The read side has not been configured.</exception>
    internal static DbContext CreateContext() =>
        AmbientTransaction.Join(CreateOwnContext());

    /// <summary>
    ///     What a read context built for the work of <paramref name="scope" /> — or of the ambient scope, when null —
    ///     would be opened from: the identity of the database it reads. One shared stand-in while the read side is
    ///     not configured, when there is only one place a row can come from.
    /// </summary>
    /// <remarks>
    ///     The same choice <see cref="CreateOwnContext" /> makes, in the same order: the scope's own read-context factory
    ///     (one per app's container), else the test database bound to the flow, else the process-wide factory. A cache
    ///     of rows keyed by it never hands one app's — or one test database's — row to another reading the same key.
    /// </remarks>
    internal static object IdentityFor(IServiceProvider? scope) =>
        ScopedFactory(scope) ?? (object?)(Db.InFlow is { Read: not null } flow ? flow : null) ?? Configured.Current ?? Unconfigured;

    /// <summary>
    ///     The read identity (<see cref="IdentityFor" />) of the work saving now — its app's read-context factory, or the
    ///     test database bound to its flow — or null when the save belongs to no app's work the process can tell apart:
    ///     what is kept for every app then goes.
    /// </summary>
    internal static object? SavedIdentity() =>
        ScopedFactory(null) ?? (object?)(Db.InFlow is { Read: not null } flow ? flow : null);

    /// <summary>
    ///     The identities reads made outside any app's work are kept under: whichever app saves, what those reads keep may
    ///     be its row, so every save drops them too.
    /// </summary>
    internal static IEnumerable<object> OutsideIdentities => [Unconfigured, .. Configured.All];

    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "As Configure(IServiceProvider): the factory is the app's own registration, which reported EF's "
                        + "IL2026 at the line that chose EF.")]
    private static DbContext CreateOwnContext()
    {
        // The work in progress's own app first — as the write side does — so two apps side by side (two tests, each
        // with its own database) never read each other's rows through the one process-wide factory.
        if (ScopedFactory(null) is { } scoped)
        {
            return scoped.CreateDbContext();
        }

        return (Db.InFlow?.Read ?? Configured.Current ?? throw new InvalidOperationException(Configured.IsTorn
            ? Db.SeveralApps
            : "The read faces have not been pointed at a database. A Rask app gets this from the host, beside "
            + "Db.Configure(app.Services); elsewhere call ReadDb.Configure(app.Services) once after building "
            + "the container. In a test, a TestDatabase (or Db.Use) binds the test that starts it and never the process: "
            + "start it in the test or its constructor, not inside an async helper, whose binding ends when it returns — "
            + "or bind it where it is read, `using var bound = database.Bind();`."))();
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "As Configure(IServiceProvider): the factory is the app's own registration, which reported EF's "
                        + "IL2026 at the line that chose EF.")]
    private static IDbContextFactory<RaskReadDbContext>? ScopedFactory(IServiceProvider? scope) =>
        (scope ?? Db.ScopeServices ?? Ambient.Needed)?.GetService<IDbContextFactory<RaskReadDbContext>>();

    // Asked once per closed generic rather than per call: the answer cannot change, and an interface
    // check on every terminal operator would be paid by every read in the app.
    private static class Side<TEntity>
    {
        internal static readonly bool IsRead = typeof(IReadModel).IsAssignableFrom(typeof(TEntity));
    }
}
