using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rask;

/// <summary>
///     Registers the built-in payload validator.
/// </summary>
internal static class RaskPayloadValidation
{
    /// <summary>
    ///     Adds the validator that checks a job's payload at <c>Jobs.Enqueue</c> and an <c>[OffThread]</c> argument before it
    ///     leaves the page. Called for you by the <c>Rask</c> package; without it nothing is checked there.
    /// </summary>
    /// <param name="services">The app's services.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddRaskPayloadValidation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IPayloadValidator, PayloadValidator>();
        return services;
    }
}
