using System.ComponentModel;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rask.Data;

/// <summary>
///     What a Rask provider package adds to EF Core's internal services so a context that is no <c>RaskDbContext</c>
///     reads a <see cref="BelongsTo{TTarget}" /> in a query as its column, as a <c>RaskDbContext</c> does. Not for apps.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class ProviderQueryServices
{
    /// <summary>Registers the reference rewrite, once however many extensions ask.</summary>
    /// <param name="services">EF Core's internal service collection.</param>
    public static void Add(IServiceCollection services) =>
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IInterceptor>(BelongsToQueryRewrite.Instance));
}
