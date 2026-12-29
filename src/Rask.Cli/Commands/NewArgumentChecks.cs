using System.Globalization;
using Rask.Cli.Scaffolding;
using Rask.Cli.Templates;
using static Rask.Cli.Commands.BatterySelection;

namespace Rask.Cli.Commands;

/// <summary>The refusals <c>rask new</c> gives before it writes anything: a bad name, a battery the template cannot host.</summary>
internal static class NewArgumentChecks
{
    /// <summary>Why the project name on this command line cannot be used as given, or null when it can.</summary>
    internal static string? NameArgumentError(ParsedArguments parsed)
    {
        // A second positional is almost always an unquoted multi-word name — `rask new My App`. Taking the
        // first and dropping the rest would scaffold a project called "My" and say nothing, which is the
        // worst outcome available: silent, wrong, and only noticed after the files are on disk. Every other
        // command in this CLI rejects a stray positional; this one used to be the exception.
        if (parsed.Positionals.Count > 1)
        {
            var joined = string.Concat(parsed.Positionals);
            return $"'rask new' takes one project name, but got {parsed.Positionals.Count.ToString(CultureInfo.InvariantCulture)}: "
                + $"{string.Join(", ", parsed.Positionals.Select(p => $"'{p}'"))}. "
                + (Identifiers.IsValidNamespaceName(joined)
                    ? $"A project name can't contain spaces — did you mean '{joined}'?"
                    : "A project name can't contain spaces.");
        }

        // Both spellings of the same answer, disagreeing. Preferring one silently means the command did
        // something the user can read the opposite of straight off their own command line.
        if (parsed.Option("name") is { } named
            && parsed.FirstPositional is { } positional
            && !named.Equals(positional, StringComparison.Ordinal))
        {
            return $"Two different project names given: '{positional}' and --name '{named}'. Pass one.";
        }

        return null;
    }

    /// <summary>Why <c>--time-zone</c> names no zone the app can run on, or null when it does (or is not given).</summary>
    /// <remarks>
    ///     An IANA id — what a Linux container, PostgreSQL and a browser app read — never a Windows one, and one this machine
    ///     knows, so a typo is refused here rather than as the new app first starts.
    /// </remarks>
    internal static string? TimeZoneError(string? zone)
    {
        if (zone is null)
        {
            return null;
        }

        if (TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var found) && found.HasIanaId)
        {
            return null;
        }

        return TimeZoneInfo.TryConvertWindowsIdToIanaId(zone, out var iana)
            ? $"--time-zone '{zone}' is a Windows zone id; name its IANA id instead, e.g. --time-zone {iana}."
            : $"--time-zone '{zone}' names no time zone this machine knows. Name an IANA zone, e.g. --time-zone Europe/London.";
    }

    /// <summary>Why the <c>--no-*</c> set cannot apply to <paramref name="template" />, or null when it can.</summary>
    internal static string? BatteryFlagError(TemplateInfo template, string[] off)
    {
        // Turning off something this template never had is a mistake worth naming: it means the command
        // line was written against a different template, and silently accepting it would hide that.
        var absent = off.Where(flag => !template.SupportedFlags.Contains(flag))
            .Select(OffFlag)
            .ToArray();
        if (absent.Length > 0)
        {
            var supported = template.SupportedFlags.Count == 0
                ? "(none)"
                : string.Join(", ", template.SupportedFlags.OrderBy(f => f, StringComparer.Ordinal));
            var rejected = string.Join(", ", absent.Select(f => "--" + f));
            return $"Template '{template.Key}' has nothing to change for: {rejected}. It supports: {supported}.";
        }

        return null;
    }
}
