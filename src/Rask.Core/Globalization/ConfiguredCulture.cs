using Rask.Values;

namespace Rask.Core.Globalization;

/// <summary>
///     A culture a settings file names — <c>"Rask": { "Cultures": [ "hu", "en-GB" ] }</c> — read where the app starts, so a
///     tag CLDR has no culture of stops the start, naming the setting and the value.
/// </summary>
internal static class ConfiguredCulture
{
    /// <summary>The culture <paramref name="value" /> names.</summary>
    /// <param name="value">The value as the settings hold it.</param>
    /// <param name="key">The setting it is under: <c>Rask:Cultures:1</c>.</param>
    /// <returns>The culture.</returns>
    /// <exception cref="InvalidOperationException">It names no culture.</exception>
    internal static Culture Of(string? value, string key) =>
        Culture.TryOf(value, out var culture)
            ? culture
            : throw new InvalidOperationException(
                $"{key} is \"{value}\", which is no culture Unicode CLDR has data for: write a BCP 47 tag CLDR knows, "
                + "such as \"hu\", \"en-GB\" or \"zh-Hant\" (Culture.SupportedValues lists them).");
}
