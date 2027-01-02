using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Rask.Core.Live;

namespace Rask.Data;

/// <summary>
///     A database that is there already, with a <c>DbContext</c> and migrations of its own: put a context of Rask's beside it, over the
///     same tables, and write the new parts of the app as aggregates.
/// </summary>
/// <remarks>
///     <para>
///         The old context goes on owning the tables and their migrations. Rask's maps the ones you declare a class for, and checks,
///         creates and migrates nothing.
///     </para>
///     <para><b>A class over a table</b></para>
///     <list type="table">
///         <listheader><term>The table has</term><description>Say in <c>Configure</c></description></listheader>
///         <item><term>a name of its own</term><description><c>b.ToTable("Destinations")</c></description></item>
///         <item><term>a column of another name</term><description><c>b.Property(d => d.Name).HasColumnName("DestinationName")</c></description></item>
///         <item><term>keys the database counts</term><description>nothing: derive from <c>Aggregate&lt;int></c></description></item>
///         <item><term>keys the app gives</term><description><c>b.Property(d => d.Id).ValueGeneratedNever()</c></description></item>
///         <item><term>times of creation and change</term><description>nothing: declare <c>Moment CreatedAt { get; }</c> and <c>UpdatedAt</c>, or leave them out</description></item>
///     </list>
///     <para>Every aggregate has a <c>Version</c>: add that column, a whole number with the default 1, in a migration of the old context.</para>
///     <para><b>A context of your own in a new app</b></para>
///     <para>
///         Register an <c>IDbContextFactory</c> of it and Rask uses that one for everything. Derive it from
///         <see cref="RaskDbContext" />, which maps the classes you declare.
///     </para>
///     <para>
///         Rask compares nothing with the database. A column the class leaves out must allow <c>NULL</c> or have a default, and a unique value needs its
///         index in the table. Map one table, run it, then the next.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Creating migrations for the second context. Two of them would own one table: only the old one migrates.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.EntityFrameworkCore;
/// using Microsoft.EntityFrameworkCore.Metadata.Builders;
///
/// public sealed partial record DestinationName(string Value) : Text(Value, MaxLength: 255);
///
/// public sealed partial class Destination : Aggregate<int>
/// {
///     public DestinationName Name { get; private set; }
///
///     public static Task<Destination> Create(CreateRequest r) => Create<Destination>(r);
///
///     public void Rename(DestinationName name) => Name = name;
///
///     public static void Configure(EntityTypeBuilder<Destination> b) => b.ToTable("Destinations");
/// }
///
/// public sealed class DomainContext(DbContextOptions<DomainContext> options) : RaskDbContext(options);
///     ]]></code>
///     <para>In <c>Program.cs</c>, beside what the app has:</para>
///     <code lang="csharp"><![CDATA[
/// builder.AddRask();
/// builder.Services.AddRaskData<DomainContext>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));
///
/// var app = builder.Build();
/// app.UseAuthentication();
/// app.UseRaskData();
/// app.MapRask<App>(pathBase: "/new");
///     ]]></code>
/// </example>
/// <page address="existing-database" title="An existing database" group="Data" order="24" steps="none" search="Add DDD aggregates to an existing EF Core database" description="Put a context of Rask's beside the DbContext and the migrations you have, over the same tables, and write the new parts of the app as aggregates." />
public static partial class RaskDataServiceCollectionExtensions
{
    /// <summary>
    /// Registers the auditing and domain-event interceptors as
    /// <see cref="ISaveChangesInterceptor"/> services, plus a <see cref="TimeProvider"/>. Add them to a
    /// context with
    /// <c>o.AddInterceptors(sp.GetServices&lt;ISaveChangesInterceptor&gt;())</c> in your
    /// <c>AddDbContext(Factory)</c> callback, and call <c>modelBuilder.ApplyRaskConventions()</c> in
    /// <c>OnModelCreating</c>. Idempotent. Domain-event dispatch needs <c>AddRaskEvents()</c>.
    /// </summary>
    /// <remarks>
    /// A raised event reaches its <c>IEventHandler</c>s in memory after the save commits, and its
    /// <c>IDurableHandler</c>s through the outbox when <c>Rask.Outbox</c> is registered — each handler chooses.
    /// </remarks>
    /// <param name="services">The services.</param>
    /// <param name="configure">
    /// Sets the writes' options — <c>o =&gt; o.OneAggregatePerTransaction = AggregatePolicy.Throw</c>. Every call's applies,
    /// in order.
    /// </param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddRaskData(this IServiceCollection services, Action<RaskDataOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<RaskDataOptions>();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddSingleton(Clock.TimeProvider); // Rask's clock, so Clock.Fake moves this battery's time too
        services.TryAddSingleton<Rask.Core.Routing.ITenantPresence, TenantPresence>(); // what the page guard asks (RequireTenant)

        // Whose pages a save through this container's contexts reads again: the host's, once AddRask says it is one.
        services.TryAddSingleton(Core.Querying.LiveQueries.ForContainer());

        AddSaveInterceptors(services);

        // The layout's banner over an archived tenant asks through Rask.Core, which knows no data layer.
        ArchivedTenant.IsCurrent = CurrentRows.CurrentTenantArchived;

#pragma warning disable S3251 // implemented only by the browser build (Browser/); a server build has nothing to wire
        AddBrowserWiring(services);
#pragma warning restore S3251

        return services;
    }

    /// <summary>
    ///     Registers the interceptors as <see cref="AddRaskData" /> does, and binds
    ///     <typeparamref name="TContext" /> as the context the model surface opens — the one behind
    ///     <c>Product.Where(…)</c> and <c>Product.Create(model)</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Naming the context here, rather than scanning for one, is what lets an app with two
    ///         databases say which one the bare <c>Product.Where(…)</c> means. It is resolved through
    ///         <see cref="IDbContextFactory{TContext}" />, so the app's own
    ///         <c>AddDbContextFactory&lt;TContext&gt;</c> — with its interceptors and its connection
    ///         string — is what actually opens the context.
    ///     </para>
    ///     <para>
    ///         One line still has to run after the container is built, to hand the model surface its
    ///         factory. A Rask app gets that from the host; anything else calls
    ///         <see cref="Db.Configure(IServiceProvider)" />:
    ///     </para>
    ///     <code>
    /// builder.Services.AddRaskData&lt;AppDbContext&gt;();
    /// builder.Services.AddDbContextFactory&lt;AppDbContext&gt;((sp, o) =&gt; o
    ///     .UseRaskSqlite(sp)
    ///     .AddInterceptors(sp.GetServices&lt;ISaveChangesInterceptor&gt;()));
    ///
    /// var app = builder.Build();
    /// Db.Configure(app.Services);
    ///     </code>
    /// </remarks>
    public static IServiceCollection AddRaskData<[DynamicallyAccessedMembers(DataTrimming.Context)] TContext>(
        this IServiceCollection services)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddRaskData();

        // Singleton and resolved lazily: IDbContextFactory<TContext> is itself a singleton, so the
        // binding never reaches into a request or session scope for the context it opens. TryAdd keeps
        // the first binding, so a second call naming another context does not silently repoint the
        // model surface out from under the first.
        services.TryAddSingleton(sp => new AmbientContextBinding(
            typeof(TContext),
            () => sp.GetRequiredService<IDbContextFactory<TContext>>().CreateDbContext()));

        services.TryAddSingleton<DatabaseRoot>();

        // A NoOverlap or HasFullTextSearch the provider would silently ignore fails the boot rather
        // than the first double booking or search. TryAddEnumerable, so a second call for the same context checks once.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, ProviderFeatureCheck<TContext>>());

        return services;
    }

    // After the stamps and versions, so a declared numbering reads the rows as they go out.
    private static void AddDeclaredWrites(IServiceCollection services) =>
        services.AddSingleton<ISaveChangesInterceptor, NumberingInterceptor>();

    // A browser app's page, and the publish that draws it (there in the desktop build): the page is the one visitor. On a server the Rask host wires the same.
    private static void AddBrowserWiring(IServiceCollection services)
    {
        if (OperatingSystem.IsBrowser() || RaskPrerender.DrawsBrowserApp)
        {
            BrowserData.Add(services);
        }
    }

    // Registration order is the interception order, once per container.
    private static void AddSaveInterceptors(IServiceCollection services)
    {
        // Registration order is the interception order; auditing is the one each container holds once.
        if (!services.Any(static d => d.ImplementationType == typeof(AuditingInterceptor)))
        {
            // Not a save interceptor at heart: it joins the app's own context to a Db.Transaction when it opens its
            // connection, so raw SQL inside the block runs inside it. Registered here so every host's contexts carry it.
            services.AddSingleton<ISaveChangesInterceptor>(AmbientTransactionInterceptor.Instance);

            // Lazy loading off unless the context's options AllowLazyLoading(): a navigation read in a loop, a render or a
            // validation would otherwise be a query nobody wrote.
            services.AddSingleton<ISaveChangesInterceptor>(LazyLoadingGuard.Instance);

            // First, so a child collection declared `= []` is one the others, and EF Core, can write into.
            services.AddSingleton<ISaveChangesInterceptor>(WritableChildrenInterceptor.Instance);

            // After the rules passed, and before the outbox and the publish read the rows' events: an aggregate's XCreated/XUpdated/XDeleted goes out with its save.
            services.AddSingleton<ISaveChangesInterceptor>(LifecycleInterceptor.Instance);

            // Before the outbox and the publish read the rows' events: a declared projection's event rides on its rows, so it is stored and published as theirs.
            services.AddSingleton<ISaveChangesInterceptor>(ProjectionInterceptor.Instance);

            // Before auditing, so a gated member it keeps unwritten is not what makes the row look changed.
            services.AddSingleton<ISaveChangesInterceptor, GatedWritesInterceptor>();
            services.AddSingleton<ISaveChangesInterceptor, AuditingInterceptor>();

            AddDeclaredWrites(services);

            // Publishes after the commit and clears the events only then, so the outbox (which reads the same events
            // in SavingChanges) sees them whichever interceptor runs first.
            services.AddSingleton<ISaveChangesInterceptor, DomainEventInterceptor>();

            // After the others have shaped the save, so it counts the rows the save writes: a second aggregate in one
            // Db.Transaction, written without manyAggregates:, meets RaskDataOptions.OneAggregatePerTransaction.
            services.AddSingleton<ISaveChangesInterceptor, OneAggregatePerTransactionInterceptor>();

            // Last, so it sees the save as the others left it. Also a transaction interceptor — EF hands the
            // same instance both roles — which is how a save inside the caller's transaction waits for its
            // commit before anyone refetches.
            services.AddSingleton<ISaveChangesInterceptor, DataChangesInterceptor>();

            // After every other: it replaces a refusal the model has a sentence for — a unique index's violation,
            // the delete of a referenced row — by throwing, and an interceptor after it would not be told the
            // save failed.
            services.AddSingleton<ISaveChangesInterceptor, ViolationMessageInterceptor>();
        }
    }
}
