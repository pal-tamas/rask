using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Server;

/// <summary>
///     What <c>AddRaskData&lt;TContext&gt;(…)</c> hands back: the steps that say more about
///     <typeparamref name="TContext" /> than where its data is.
/// </summary>
/// <typeparam name="TContext">The context <c>AddRaskData</c> registered.</typeparam>
/// <remarks>
///     <code>
/// builder.Services.AddRaskData&lt;TaDomain&gt;(o =&gt; o.UseSqlServer(connection)).OwnsSchema();
///     </code>
/// </remarks>
public sealed class DataBuilder<TContext>
    where TContext : DbContext
{
    internal DataBuilder(IServiceCollection services) => Services = services;

    /// <summary>The service collection <c>AddRaskData</c> registered into, to go on registering with.</summary>
    public IServiceCollection Services { get; }

    /// <summary>
    ///     Makes <typeparamref name="TContext" />'s migrations the owner of the database: the host checks it against them as
    ///     it starts, before anything else runs, and answers <c>dotnet App.dll rask db migrate|pending</c>.
    /// </summary>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     <para>
    ///         Without it a hand-wired host creates, migrates and checks nothing, which is what an app whose schema is
    ///         owned elsewhere needs. With it the host does what a <c>RaskApp</c> does: in its <c>StartingAsync</c>, ahead
    ///         of every hosted service and of the web server, a database behind the migrations — or a model changed since
    ///         the last one — stops the start, naming what is pending. <c>rask deploy</c> applies them as a step of its own,
    ///         with the new image, while the version before it still serves.
    ///     </para>
    ///     <para>
    ///         In Development the host applies the pending migrations itself as it starts, so a clone runs with
    ///         <c>dotnet run</c> alone; <c>Rask:Database:MigrateOnStart</c> (true or false) says otherwise either way.
    ///     </para>
    /// </remarks>
    public DataBuilder<TContext> OwnsSchema()
    {
        // One instance, both the start's check and what `dotnet App.dll rask db pending|migrate` asks (AppCommand) —
        // which this host answers instead of starting, as a RaskApp does (AppCommandLifetime).
        Services.AddSingleton<SchemaOnStart<TContext>>();
        Services.AddSingleton<IAppMigration>(static sp => sp.GetRequiredService<SchemaOnStart<TContext>>());
        Services.AddHostedService(static sp => sp.GetRequiredService<SchemaOnStart<TContext>>());
        AppCommandLifetime.Register(Services);
        return this;
    }
}
