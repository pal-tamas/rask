using Microsoft.Extensions.Configuration;
using Rask.Core.Globalization;

namespace Rask;

/// <summary>
///     The app's culture options, built once: <c>Rask:Cultures</c>, then the code's <c>configureCulture</c> — run exactly
///     once — then the clock its first language leaves (<see cref="HomeRegionClock" />). Built as <c>AddRask</c> runs, from
///     the configuration the host was built with, since the wall clock needs its zone then (a design-time factory never
///     maps the app); where that configuration is only a factory's, as the container first asks for them.
/// </summary>
internal sealed class AppCultureOptions(
    Action<IConfigurationSection, RaskCultureOptions> bind, Action<RaskCultureOptions>? configure, HomeRegionClock clock)
{
    private readonly Lock _gate = new();
    private RaskCultureOptions? _built;

    internal RaskCultureOptions Build(IConfiguration? configuration)
    {
        lock (_gate)
        {
            if (_built is null)
            {
                var options = new RaskCultureOptions();
                if (configuration is not null)
                {
                    bind(configuration.GetSection("Rask:Cultures"), options);
                }

                configure?.Invoke(options);
                clock.Apply(options);
                _built = options;
            }

            return _built;
        }
    }
}
