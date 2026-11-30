using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>
///     Adds <see cref="TextOrderTranslationConvention" /> for the app's language to the model of every context a Rask
///     provider configures (<see cref="IAppTextCulture" />): nothing in the app names how its text compares.
/// </summary>
/// <param name="services">EF Core's internal service provider.</param>
internal sealed class TextOrderConventionSetPlugin(IServiceProvider services) : IConventionSetPlugin
{
    public ConventionSet ModifyConventions(ConventionSet conventionSet)
    {
        if (services.GetService<IDbContextOptions>()?.Extensions.OfType<IAppTextCulture>().FirstOrDefault() is { } carrier)
        {
            conventionSet.Add(TextOrderTranslationConvention.For(carrier.TextCulture, services));
        }

        return conventionSet;
    }

    /// <summary>Registers the plugin in EF Core's internal services, once however many extensions ask.</summary>
    internal static void Register(IServiceCollection services) =>
        new EntityFrameworkServicesBuilder(services).TryAdd<IConventionSetPlugin, TextOrderConventionSetPlugin>();
}
