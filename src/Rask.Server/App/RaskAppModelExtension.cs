using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;

namespace Rask;

/// <summary>
/// What every context <c>UseRaskDatabase</c> builds carries, so they all share one set of EF Core's internal services:
/// <see cref="RaskAppDbContext" />'s model cache key and Rask's migrations differ.
/// </summary>
internal sealed class RaskAppModelExtension : IDbContextOptionsExtension
{
    private DbContextOptionsExtensionInfo? _info;

    public DbContextOptionsExtensionInfo Info => _info ??= new ExtensionInfo(this);

    // Added, not tried: the provider registers EF Core's own key factory first, and the last registration wins.
    public void ApplyServices(IServiceCollection services)
    {
        services.AddSingleton<IModelCacheKeyFactory, RaskAppModelCacheKeyFactory>();

        // Carried by every RaskAppDbContext, whichever provider: a collection of value objects turned NOT NULL is
        // filled with [] by its migration.
        RaskMigrationsModelDiffer.Register(services);
    }

    public void Validate(IDbContextOptions options)
    {
    }

    private sealed class ExtensionInfo(RaskAppModelExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider => false;

        public override string LogFragment => "with Rask's app model ";

        // What it registers is the same for every context, so they all share one internal service provider; the model is
        // told apart by RaskAppModelCacheKeyFactory instead.
        public override int GetServiceProviderHashCode() => 0;

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is ExtensionInfo;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) =>
            debugInfo["Rask:AppModel"] = "1";
    }
}
