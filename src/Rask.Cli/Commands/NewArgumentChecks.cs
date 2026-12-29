using System.Globalization;
using Rask.Cli.Scaffolding;
using Rask.Cli.Templates;
using static Rask.Cli.Commands.BatterySelection;

namespace Rask.Cli.Commands;

/// <summary>The refusals <c>rask new</c> gives before it writes anything: a bad name, a battery the template cannot host, a retired flag.</summary>
internal static class NewArgumentChecks
{
    /// <summary>
    /// The server batteries that used to have a <c>--no-*</c> flag, by flag name: capitalized, each is its
    /// <c>app.Configure</c> member and its <c>Rask:</c> section.
    /// </summary>
    /// <remarks>
    /// Every server battery is always on now, and one whose external piece is not configured stays inert instead of
    /// failing the start, so there is nothing left for these flags to switch. <c>pwa</c> is not in the list: it is
    /// still a flag on a browser-WASM template (the browser app's <c>host.UsePwa</c>), so the server's
    /// <c>--no-pwa</c> is refused in <see cref="BatteryFlagError"/>, which knows the template.
    /// </remarks>
    private static readonly string[] AlwaysOnBatteries =
        ["mail", "cache", "storage", "push", "snapshots", "logs", "ops", "cqrs"];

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
        // The server's PWA is one of its batteries, so it is always on and --no-pwa is gone there. It stays a flag on a
        // browser-WASM template, so this is the one retirement that needs the template to tell.
        if (off.Contains("pwa") && !template.SupportedFlags.Contains("pwa") && template.SupportedFlags.Contains("data"))
        {
            return AlwaysOnMessage("no-pwa", "Pwa");
        }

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

    /// <summary>
    /// The flags that used to turn a battery <em>on</em>, and are gone now that every battery is on by
    /// default — mapped to the answer that says so.
    /// </summary>
    /// <remarks>
    /// Rejected with a targeted message rather than kept as a silent no-op. A flag the CLI accepts and
    /// then disregards is this repository's most expensive bug class — it is what <c>--template native</c>
    /// did, and the reason <c>--tailwind</c> is refused on the WASM templates instead of ignored.
    /// </remarks>
    internal static string? RetiredFlagError(IReadOnlyList<string> args) =>
        args
            .Where(arg => arg.StartsWith("--", StringComparison.Ordinal))
            // `--flag=false` is a spelling the parser accepts, so match the prefix too rather than only
            // the bare token.
            .Select(arg => RetiredFlagMessage(arg[2..].Split('=')[0]))
            .FirstOrDefault(message => message is not null);

    internal static string? RetiredFlagMessage(string name)
    {
        // Both named an answer on an axis that no longer exists. Tailwind is not an option a project
        // picks, it is what a Rask project is styled with — so there is nothing left for either flag
        // to mean, and someone's muscle memory still has them in it.
        if (name.Equals("tailwind", StringComparison.Ordinal))
        {
            return "--tailwind is gone: Tailwind is built in, so every project is scaffolded with it.";
        }

        if (name.Equals("bootstrap", StringComparison.Ordinal))
        {
            return "--bootstrap is gone: Rask.Bootstrap has been removed and every project is styled "
                + "with Tailwind, which is built in.";
        }

        if (name.Equals("auth", StringComparison.Ordinal))
        {
            return "--auth is gone: every app with a database has accounts now. Register, sign in and "
                + "sign out work out of the box, and /login, /register and /logout are already routed. "
                + "To do without them, delete Features/Shared/User.cs: with no user type, auth stays quiet.";
        }

        if (name.Equals("all-batteries", StringComparison.Ordinal))
        {
            return "--all-batteries is gone: every server battery is always on now, and one whose external piece "
                + "is not configured stays inert. The only one a project can leave out is the database: --no-data.";
        }

        // Ahead of the general case, which would say "on by default now" and send the reader looking
        // for a --no- that no longer exists either.
        if (name.Equals("localization", StringComparison.Ordinal)
            || name.Equals("no-localization", StringComparison.Ordinal)
            || name.Equals("culture", StringComparison.Ordinal))
        {
            return $"--{name} is gone: the languages an app ships are configured under Rask:Cultures in "
                + "appsettings.json (wwwroot/appsettings.json for a wasm app), not on this command line. "
                + "A new project starts with English, and adding a language is an entry in the "
                + "\"Cultures\" list it already has — see " + DocsSite.Guides + "localization/.";
        }

        // Jobs left the battery list when they became part of every app with a database: neither spelling
        // has anything to switch, and the general case would point at a --no-jobs that is gone too.
        if (name.Equals("jobs", StringComparison.Ordinal) || name.Equals("no-jobs", StringComparison.Ordinal))
        {
            return $"--{name} is gone: background jobs come with the database, so every app that has one "
                + "has them. To do without both, pass --no-data.";
        }

        return BatteryFlagMessage(name);
    }

    /// <summary>The answer to a battery's bare flag, or to a <c>--no-*</c> one that is gone; null for a flag that stands.</summary>
    private static string? BatteryFlagMessage(string name)
    {
        // Both spellings: the bare one used to turn the battery on, the --no- one to leave it out.
        var battery = name.StartsWith("no-", StringComparison.Ordinal) ? name[3..] : name;
        if (Array.IndexOf(AlwaysOnBatteries, battery) >= 0)
        {
            // The events took Rask.Cqrs' place, and their section is Rask:Events.
            var area = string.Equals(battery, "cqrs", StringComparison.Ordinal)
                ? "Events"
                : char.ToUpperInvariant(battery[0]) + battery[1..];
            return AlwaysOnMessage(name, area);
        }

        if (Array.IndexOf(BatteryFlags, name) >= 0)
        {
            return $"--{name} is on by default now, so there is nothing to turn on. "
                + $"Pass --no-{name} to leave it out.";
        }

        return null;
    }

    /// <summary>The answer to a flag that switched a server battery which is always on now.</summary>
    private static string AlwaysOnMessage(string flag, string area) =>
        $"--{flag} is gone: every server battery is always on, and one whose external piece is not configured "
        + "(an SMTP server, a bucket's keys, a VAPID pair) stays inert and the dashboard's System page says so. "
        + $"Configure it under Rask:{area} in appsettings.json, or with c.{area} in Program.cs's app.Configure.";
}
