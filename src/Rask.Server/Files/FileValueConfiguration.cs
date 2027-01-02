using System.Globalization;
using Microsoft.Extensions.Configuration;
using Rask.Values;

namespace Rask.Server.Files;

/// <summary>
///     Reads what the configuration says over each file value object's declared rules — <c>Rask:Uploads:InvoiceScan:MaxSize</c>
///     (bytes) and <c>Rask:Uploads:InvoiceScan:Types</c> (a list, or <c>".pdf,.jpg"</c>) — once, as the host maps Rask.
/// </summary>
/// <remarks>
///     A child of <c>Rask:Uploads</c> that holds keys of its own names a value object; the section's plain values
///     (<c>MaxFileSize</c>, …) are <see cref="RaskUploadOptions" />. A size that is no whole number of bytes, or a negative
///     one, stops the start and names the key.
/// </remarks>
internal static class FileValueConfiguration
{
    private const string Section = "Rask:Uploads";

    /// <summary>Hands the configured limits to every file value object made from now on.</summary>
    /// <param name="services">The host's services, whose configuration is read.</param>
    /// <exception cref="InvalidOperationException">A configured size cannot be a size.</exception>
    internal static void Bind(IServiceProvider services)
    {
        if (services.GetService(typeof(IConfiguration)) is IConfiguration configuration)
        {
            UploadLimits.Set(Read(configuration));
        }
    }

    /// <summary>What <paramref name="configuration" /> says of each file value object, by its name.</summary>
    /// <param name="configuration">The app's configuration.</param>
    /// <returns>Each value object's name and its limits; none for a section that names none.</returns>
    /// <exception cref="InvalidOperationException">A configured size cannot be a size.</exception>
    internal static List<KeyValuePair<string, UploadLimits.Limit>> Read(IConfiguration configuration) =>
        [.. configuration.GetSection(Section).GetChildren()
            .Where(static named => named.Value is null && named.GetChildren().Any())
            .Select(static named => KeyValuePair.Create(named.Key, Limit(named)))];

    private static UploadLimits.Limit Limit(IConfigurationSection named) => new(MaxSize(named), Types(named.GetSection("Types")));

    private static long? MaxSize(IConfigurationSection named)
    {
        if (named["MaxSize"] is not { Length: > 0 } text)
        {
            return null;
        }

        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes) && bytes >= 0
            ? bytes
            : throw new InvalidOperationException(
                $"{Section}:{named.Key}:MaxSize is '{text}', which is no size: write the most bytes the file may hold, a whole number (10485760 for 10 MB).");
    }

    private static IReadOnlyList<string>? Types(IConfigurationSection types)
    {
        if (types.Value is { } listed)
        {
            return FileRules.Extensions(listed.Split(','));
        }

        var items = types.GetChildren().Select(static item => item.Value ?? "").ToList();
        return items.Count == 0 ? null : FileRules.Extensions(items);
    }
}
