using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Rask;

/// <summary>Adds <see cref="RaskAppModelExtension" /> to a context's options.</summary>
internal static class RaskAppModelDbContextOptionsExtensions
{
    internal static DbContextOptionsBuilder WithRaskAppModel(this DbContextOptionsBuilder builder)
    {
        ((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(new RaskAppModelExtension());
        return builder;
    }
}
