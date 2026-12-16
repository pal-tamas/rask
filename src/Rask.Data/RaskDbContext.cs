using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Rask.Data;

/// <summary>
///     The application's <see cref="DbContext" />, so the application does not have to write one.
/// </summary>
/// <remarks>
///     <para>
///         Its model is <see cref="ModelRegistry" /> — every <see cref="Aggregate{TId}" /> the source generator
///         found, with Rask's conventions applied and each entity's own static <c>Configure</c> run
///         last. Declaring an entity is the whole of what an app does; there is no context class, no
///         <c>DbSet</c> property, and no <see cref="IEntityTypeConfiguration{TEntity}" /> to write.
///     </para>
///     <para>
///         The model surface (<c>Product.Where(…)</c>, <c>Product.Create(model)</c>) reaches it with
///         nothing injected — a Rask session outlives any context, so what is registered is an
///         <see cref="IDbContextFactory{TContext}" /> and each call opens its own. The writes on the type
///         (<c>Product.Create</c>, <c>Update</c>, <c>Delete</c>) do the same, or join a context
///         they are handed; anything richer injects that factory (or, in a scoped handler, the context) and uses
///         EF Core directly.
///     </para>
///     <para>
///         <b>An app that outgrows this writes its own context and Rask steps aside.</b> Registering an
///         <c>IDbContextFactory&lt;YourContext&gt;</c> is enough — the batteries bind the model surface to
///         the context the app registered, and this one is never used. Call
///         <c>modelBuilder.ApplyRaskConventions()</c> (or <c>ModelRegistry.Apply(modelBuilder)</c> to keep
///         the generated model too) from its <c>OnModelCreating</c>.
///     </para>
/// </remarks>
public class RaskDbContext : DbContext, ITenantScoped, ITenantReadGuarded
{
    private TenantReadState? _tenantReads;

    /// <summary>Creates the context with the options the host registered.</summary>
    [RequiresUnreferencedCode(DataTrimming.EfCoreUnreferencedCode)]
    public RaskDbContext(DbContextOptions<RaskDbContext> options)
        : base(Configured(options))
    {
    }

    /// <summary>Creates the context for a derived type supplying its own options.</summary>
    [RequiresUnreferencedCode(DataTrimming.EfCoreUnreferencedCode)]
    protected RaskDbContext(DbContextOptions options)
        : base(Configured(options))
    {
    }

    /// <inheritdoc />
    /// <remarks>
    ///     An explicit <c>Tenant.Use(id)</c> or <c>Tenant.Across()</c> wins; otherwise the tenant
    ///     is the one on the signed-in principal, which is what makes a page filter correctly without
    ///     anything being passed to it.
    /// </remarks>
    public Guid? CurrentTenant => TenantInFlight.Resolve();

    /// <inheritdoc />
    TenantReadState ITenantReadGuarded.TenantReads => _tenantReads ??= new TenantReadState();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        base.OnModelCreating(modelBuilder);
        ModelRegistry.Apply(modelBuilder, this);
    }

    /// <inheritdoc />
    /// <remarks>
    ///     <para>
    ///         Silences EF Core's <c>NoEntityTypeConfigurationsWarning</c> (event 10632): "No
    ///         instantiatable types implementing <c>IEntityTypeConfiguration</c> were found while scanning
    ///         assembly '…'".
    ///     </para>
    ///     <para>
    ///         In an EF app that warning is a typo-catcher — you called
    ///         <c>ApplyConfigurationsFromAssembly</c> and pointed it at the wrong assembly. In a Rask app it
    ///         is the <b>normal state</b>: the whole point of deriving from <c>Aggregate&lt;TId&gt;</c> is
    ///         that there is no DbSet, no configuration class and no registration to write, so an app can
    ///         map its entire model and still own not one <c>IEntityTypeConfiguration</c>. The scaffold
    ///         keeps the <c>ApplyConfigurationsFromAssembly</c> call — so that adding a configuration class
    ///         later Just Works — and it therefore warned on the first <c>rask db update</c> of every new
    ///         project, about a file the user was never told to write.
    ///     </para>
    ///     <para>
    ///         Suppressed here rather than in the template, so it is true of every Rask context however its
    ///         options were built, and <c>Ignore</c> rather than the app's own
    ///         <c>ConfigureWarnings</c> so an app that genuinely wants the check back can still
    ///         <c>Throw</c> or <c>Log</c> it — a later call wins.
    ///     </para>
    ///     <para>
    ///         Also keeps EF Core's Error entries for a save it refused out of the log, when the model words that
    ///         refusal as a sentence (a <c>Unique</c> value, a refused delete). Every other failure is
    ///         logged as it always was.
    ///     </para>
    /// </remarks>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        base.OnConfiguring(optionsBuilder);
        Configure(optionsBuilder);
    }

    // EF Core builds a context's internal services in its constructor from the options it is handed, and again from the
    // ones OnConfiguring leaves; each distinct set counts towards the twenty a process may build. Handed what
    // OnConfiguring adds, the two are one set, however the options were built. Options that already say it — a Rask
    // host's — are passed on as they are.
    private static TOptions Configured<TOptions>(TOptions options)
        where TOptions : DbContextOptions
    {
        ArgumentNullException.ThrowIfNull(options);
        if (IsConfigured(options))
        {
            return options;
        }

        var builder = new DbContextOptionsBuilder(options);
        Configure(builder);
        return (TOptions)builder.Options;
    }

    private static bool IsConfigured(DbContextOptions options) =>
        options.FindExtension<ViolationLoggingOptionsExtension>() is not null
        && options.FindExtension<JoinedTransactionGuardOptionsExtension>() is not null
        && options.FindExtension<CoreOptionsExtension>() is { } core
        && core.WarningsConfiguration.GetBehavior(CoreEventId.NoEntityTypeConfigurationsWarning) == WarningBehavior.Ignore
        && core.Interceptors?.Contains(WritableChildrenInterceptor.Instance) == true
        && core.Interceptors.Contains(TenantReadGuard.Instance);

    private static void Configure(DbContextOptionsBuilder optionsBuilder)
    {
        WithSharedWarnings(optionsBuilder);

        // A child collection declared `= []` is filled through it, so a context configured without it gets it here.
        if (optionsBuilder.Options.FindExtension<CoreOptionsExtension>()?.Interceptors?
                .Contains(WritableChildrenInterceptor.Instance) != true)
        {
            optionsBuilder.AddInterceptors(WritableChildrenInterceptor.Instance);
        }
    }

    /// <summary>
    ///     The warnings a Rask context configures for itself, and the logging that keeps a refusal the model words as a
    ///     sentence out of the log, for the places that build its options to say up front.
    /// </summary>
    /// <param name="optionsBuilder">The options being built.</param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     EF Core builds a context's internal services twice when <see cref="OnConfiguring" /> changes what its
    ///     constructor was given — once for the options passed in, once for the configured ones — and refuses a process
    ///     that builds more than twenty. Options that already say this are left the same by <see cref="OnConfiguring" />,
    ///     so the context shares one set.
    /// </remarks>
    internal static DbContextOptionsBuilder WithSharedWarnings(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.ConfigureWarnings(static warnings => warnings.Ignore(CoreEventId.NoEntityTypeConfigurationsWarning));

        // A refusal the model words as a sentence is the app's answer, not a database error to log.
        ViolationLoggingOptionsExtension.Add(optionsBuilder);

        // A BeginTransaction inside Db.Transaction is refused with the reason, before EF Core's own refusal.
        JoinedTransactionGuardOptionsExtension.Add(optionsBuilder);

        // `t.Quantity.Value` in a query reads the value object's column.
        ValueObjectQueryOptionsExtension.Add(optionsBuilder);

        // A row of another tenant stops the read that met it (TenantReadGuard): the tenant filter fails closed.
        AddTenantReadGuard(optionsBuilder);
        return optionsBuilder;
    }

    /// <summary>Adds <see cref="TenantReadGuard" /> to <paramref name="optionsBuilder" /> once.</summary>
    internal static void AddTenantReadGuard(DbContextOptionsBuilder optionsBuilder)
    {
        if (optionsBuilder.Options.FindExtension<CoreOptionsExtension>()?.Interceptors?.Contains(TenantReadGuard.Instance) != true)
        {
            optionsBuilder.AddInterceptors(TenantReadGuard.Instance);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    ///     Where the strongly-typed ids get their value converters. It has to be here rather than in
    ///     <see cref="OnModelCreating" />: EF Core reads conventions first, and a converter registered
    ///     after the model is built never reaches the key it was written for.
    /// </remarks>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        base.ConfigureConventions(configurationBuilder);
        ModelRegistry.ApplyConventions(configurationBuilder);
    }
}
