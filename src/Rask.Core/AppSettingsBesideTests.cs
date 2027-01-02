using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Rask.Core;

/// <summary>
///     A setting of the app's, read in its tests as the app reads it as it starts: the environment
///     (<c>Rask__TimeZone</c>) over <c>appsettings.Test.json</c> over <c>appsettings.json</c> beside the tests — which a test
///     project that references the app gets copied from it.
/// </summary>
internal static class AppSettingsBesideTests
{
    /// <summary>The environment a test boots its app in (<c>Rendered.Visit</c>), whose appsettings file is read over the base one.</summary>
    private const string TestEnvironment = "Test";

    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>
    ///     What the app's code names for <paramref name="key" />, written into its assembly as <c>AssemblyMetadata</c> by the
    ///     generator that writes its design-time factory; null where the code names nothing.
    /// </summary>
    /// <param name="metadata">The app assembly's <c>AssemblyMetadata</c>.</param>
    /// <param name="key">The key the metadata is written under — the one appsettings.json would use.</param>
    internal static string? Coded(IEnumerable<AssemblyMetadataAttribute> metadata, string key) =>
        metadata.LastOrDefault(m => string.Equals(m.Key, key, StringComparison.Ordinal))?.Value is { Length: > 0 } value ? value : null;

    /// <summary>The value at <paramref name="key" /> (<c>Rask:Cultures:0</c> for an array's first entry), or null where none says one.</summary>
    /// <param name="directory">Where the tests run from, beside the appsettings files.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="key">The configuration key, its parts separated by <c>:</c>.</param>
    internal static string? Read(string directory, Func<string, string?> environment, string key)
    {
        ArgumentNullException.ThrowIfNull(environment);

        if (environment(key.Replace(":", "__", StringComparison.Ordinal)) is { Length: > 0 } fromEnvironment)
        {
            return fromEnvironment;
        }

        return FromFile(Path.Combine(directory, $"appsettings.{TestEnvironment}.json"), key)
               ?? FromFile(Path.Combine(directory, "appsettings.json"), key);
    }

    private static string? FromFile(string path, string key)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var settings = JsonDocument.Parse(File.ReadAllText(path), Lenient);
        var node = settings.RootElement;
        foreach (var part in key.Split(':'))
        {
            if (Child(node, part) is not { } child)
            {
                return null;
            }

            node = child;
        }

        return node.ValueKind == JsonValueKind.String && node.GetString() is { Length: > 0 } value ? value : null;
    }

    // Configuration keys are matched without regard to case, as IConfiguration matches them; an array's entries are keyed
    // by their index, as IConfiguration keys them.
    private static JsonElement? Child(JsonElement node, string name)
    {
        if (node.ValueKind == JsonValueKind.Array)
        {
            return int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < node.GetArrayLength()
                ? node[index]
                : null;
        }

        if (node.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in node.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }
}
