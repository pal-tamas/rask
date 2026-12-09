// EF1001: SqlServerCompiledQueryCacheKeyGenerator is the provider's own compiled-query cache key generator, in its Internal
// namespace; the zone is added to the key it makes (ZonedQueryCacheKeys), which needs it by its type.
#pragma warning disable EF1001

using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.SqlServer.Query.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Data;

namespace Rask.SqlServer;

/// <summary>
/// The options extension <c>UseRaskSqlServer</c> adds: it registers <see cref="RaskSqlServerConventionSetPlugin"/>
/// in EF's internal service provider, translates <c>end - start</c> between two dates
/// (<see cref="SqlServerDurationTranslatorPlugin"/>), and carries the <see cref="SqlServerOptions"/> the connection interceptor
/// applies, and the app's language its text is ordered in (<see cref="SqlServerTextOrder"/>).
/// </summary>
/// <remarks>
/// Carrying the options HERE is what makes a second <c>UseRaskSqlServer</c> call override the first: EF keeps one
/// extension per type and each call replaces it, whereas an interceptor that captured its own options would stack
/// beside the next one and keep sending the first call's settings.
/// </remarks>
/// <param name="options">The validated settings of the call that added this extension.</param>
/// <param name="textOrder">The app's language, and whether a text <c>ORDER BY</c> needs its collation written.</param>
internal sealed class RaskSqlServerOptionsExtension(SqlServerOptions options, SqlServerTextOrder textOrder)
    : IDbContextOptionsExtension
{
    private DbContextOptionsExtensionInfo? _info;

    /// <summary>The settings the connection interceptor sends on each open.</summary>
    internal SqlServerOptions Options { get; } = options;

    /// <summary>The app's language's order, which the SQL writer and the database's creation read.</summary>
    internal SqlServerTextOrder TextOrder { get; } = textOrder;

    public DbContextOptionsExtensionInfo Info => _info ??= new ExtensionInfo(this);

    // EF Core's services builder activates the plugin by reflection without a trimming annotation, so its constructor
    // is kept here.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(SqlServerDurationTranslatorPlugin))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RaskSqlServerMigrationsSqlGenerator))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(SqlServerMomentDayTranslator))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(ZonedQueryCacheKeys<SqlServerCompiledQueryCacheKeyGenerator>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(SqlServerInTextOrderTranslator))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RaskSqlServerQuerySqlGeneratorFactory))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RelationalModelUpFront))]
    public void ApplyServices(IServiceCollection services)
    {
        // The app's language: what InTextOrder() writes, what a new database is created in, and — where the database's
        // own collation is another — what every text ORDER BY says. Added, not tried, for the factory: the provider
        // registers its own, and the last registration wins.
        services.AddSingleton(TextOrder);
        new EntityFrameworkRelationalServicesBuilder(services).TryAdd<IMethodCallTranslatorPlugin, SqlServerInTextOrderTranslator>();
        if (TextOrder.OrdersByCollation)
        {
            services.AddSingleton<IQuerySqlGeneratorFactory, RaskSqlServerQuerySqlGeneratorFactory>();
        }

        new EntityFrameworkRelationalServicesBuilder(services)
            .TryAdd<IConventionSetPlugin, RaskSqlServerConventionSetPlugin>()
            .TryAdd<IMethodCallTranslatorPlugin, SqlServerDurationTranslatorPlugin>()
            .TryAdd<IMemberTranslatorPlugin, SqlServerDurationTranslatorPlugin>()
            .TryAdd<IMemberTranslatorPlugin, SqlServerMomentDayTranslator>();

        // `f.Vehicle == vehicleId` compares the reference's column, as RaskDbContext's own extension makes it.
        ProviderQueryServices.Add(services);

        // `end - start` between two dates reaches the plugin above as a call it can translate.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IInterceptor>(QueryDuration.Interceptor));

        // Carried by every UseRaskSqlServer context: a collection of value objects turned NOT NULL is filled with [].
        RaskMigrationsModelDiffer.Register(services);

        // The relational model is built with the model, not raced for by the first saves and queries (RelationalModelUpFront).
        RelationalModelUpFront.Register(services);

        // A column of moments kept as the wall clock is rewritten to UTC as its migration applies (MomentsInUtc).
        // Added, not tried, as the differ is: the provider registers its own generator, and the last registration wins.
        services.AddScoped<IMigrationsSqlGenerator, RaskSqlServerMigrationsSqlGenerator>();

        // A moment's day is written with the zone in its SQL (SqlServerMomentDayTranslator), so the zone is a part of
        // every compiled query's cache key: a query run again under another zone is compiled again for it.
        ZonedQueryCacheKeys.Register<SqlServerCompiledQueryCacheKeyGenerator>(services);

        // An optional value object whose members are all optional is held in its row's columns (OptionalComplexValues).
        // Added, not tried: the provider registers its own validator, and the last registration wins.
        services.AddSingleton<IModelValidator, RaskSqlServerModelValidator>();
    }

    public void Validate(IDbContextOptions options)
    {
    }

    private sealed class ExtensionInfo(RaskSqlServerOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        private SqlServerTextOrder Order { get; } = extension.TextOrder;

        public override bool IsDatabaseProvider => false;

        public override string LogFragment => $"using Rask SQL Server conventions in {Order.Culture} ";

        // Instances of one language, written the same way, register the same thing, so they share an internal service
        // provider; another language is another model.
        public override int GetServiceProviderHashCode() =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(Order.Culture), Order.OrdersByCollation);

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) =>
            other is ExtensionInfo info
            && string.Equals(info.Order.Culture, Order.Culture, StringComparison.OrdinalIgnoreCase)
            && info.Order.OrdersByCollation == Order.OrdersByCollation;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo)
        {
            debugInfo["Rask:SqlServerConventions"] = Order.Culture;
            debugInfo["Rask:SqlServerTextOrderBy"] = Order.OrdersByCollation ? Order.Collation : "the database's";
        }
    }
}
