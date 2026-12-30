using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Globalization;
using Rask.Values;

namespace UiTests;

/// <summary>
///     Every test here runs as in an app that ships English and Hungarian, and reads English unless it says
///     otherwise.
/// </summary>
/// <remarks>
///     The kit's own Hungarian applies only once an app names its languages, and that switch is process-wide
///     with no public way back. Turned on by one test it would reach whichever tests ran after it, so it is on
///     for all of them from the start — which also holds every other test to what a localized app renders.
/// </remarks>
internal static class KitCulture
{
    [ModuleInitializer]
    internal static void AnAppThatShipsEnglishAndHungarian()
    {
        new ServiceCollection().AddRaskCulture(options =>
        {
            options.SupportedCultures.Add(Culture.En);
            options.SupportedCultures.Add(Culture.Hu);
        });

        // The machine's language is not the test's business: a Hungarian desktop would otherwise fail every
        // assertion on an English label.
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("en-US");
    }
}
