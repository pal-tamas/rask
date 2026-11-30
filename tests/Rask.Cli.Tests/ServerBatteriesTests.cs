using Rask.Cli.Commands;
using Rask.Cli.Scaffolding;
using Rask.Cli.Templates;

namespace Rask.Cli.Tests;

/// <summary>
/// What <c>rask new</c>'s flags add up to. Every server battery is always on in a RaskApp, so the only choices left
/// are the database (<c>--no-data</c>), the browser app's PWA on a WASM template, Docker and the test project.
/// </summary>
/// <remarks>
/// Driven through <c>BatterySelection.ToBatteries</c> so the flag names the user actually types are part of what
/// is under test, rather than a hand-built option set that could drift from the parser.
/// </remarks>
public sealed class ServerBatteriesTests
{
    public static TheoryData<string> AlwaysOnBatteries =>
        ["mail", "cache", "storage", "push", "snapshots", "logs", "ops", "cqrs"];

    [Theory]
    [MemberData(nameof(AlwaysOnBatteries))]
    public void An_always_on_server_battery_is_no_flag_of_any_template(string battery)
    {
        var supported = TemplateCatalog.All.SelectMany(template => template.SupportedFlags);

        var flags = BatterySelection.FeatureFlags;

        Assert.DoesNotContain(battery, flags);
        Assert.DoesNotContain(battery, supported);
    }

    [Fact]
    public void A_bare_new_turns_on_everything_the_server_template_offers()
    {
        var server = TemplateCatalog.Default;

        var all = BatterySelection.ToBatteries(server, []);

        Assert.True(all.Data);
        Assert.True(all.Docker);
        Assert.True(all.Tests);
        Assert.True(all.Localization);
    }

    [Fact]
    public void The_defaults_leave_nothing_off()
    {
        // Asserted over the whole flag list rather than property by property, so a choice added with a
        // default of off cannot slip in here unnoticed.
        var all = BatterySelection.ToBatteries(TemplateCatalog.Default, []);

        var off = TemplateCatalog.Default.SupportedFlags
            .Where(flag => !BatterySelection.Includes(all, flag))
            .OrderBy(flag => flag, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            off.Length == 0,
            $"The server template supports --{string.Join(", --", off)} but a bare `rask new` leaves "
            + "them off. Batteries are included: anything a template supports is on unless --no-* says "
            + "otherwise.");
    }

    [Fact]
    public void The_server_template_has_no_pwa_flag_because_its_pwa_is_a_battery()
    {
        var server = TemplateCatalog.Default;

        var flags = server.SupportedFlags;

        Assert.DoesNotContain("pwa", flags);
        Assert.Equal(new[] { "data", "docker", "tests" }, flags.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_template_only_gets_the_choices_it_supports()
    {
        // The default set is template.SupportedFlags rather than a per-template list someone maintains, so
        // a browser-WASM SPA with no host to put a database in simply never sees one.
        _ = TemplateCatalog.TryGet("wasm", out var wasm);

        var batteries = BatterySelection.ToBatteries(wasm, []);

        Assert.True(batteries.Pwa);
        Assert.True(batteries.Docker);
        Assert.False(batteries.Data);

        // Not a flag: a browser app ships the English string catalog, as a server app does.
        Assert.True(batteries.Localization);
    }

    [Fact]
    public void Wasm_hosted_keeps_the_browser_apps_pwa_and_the_database_as_choices()
    {
        _ = TemplateCatalog.TryGet("wasm-hosted", out var hosted);

        var flags = hosted.SupportedFlags;

        Assert.Equal(new[] { "data", "docker", "pwa" }, flags.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Turning_data_off_leaves_the_other_choices_standing()
    {
        var server = TemplateCatalog.Default;

        var batteries = BatterySelection.ToBatteries(server, ["data"]);

        Assert.False(batteries.Data);
        Assert.True(batteries.Docker);
        Assert.True(batteries.Tests);
    }

    [Fact]
    public void Turning_the_pwa_off_on_wasm_leaves_the_rest_alone()
    {
        _ = TemplateCatalog.TryGet("wasm", out var wasm);

        var batteries = BatterySelection.ToBatteries(wasm, ["pwa"]);

        Assert.False(batteries.Pwa);
        Assert.True(batteries.Docker);
        Assert.True(batteries.Tests);
    }

    [Fact]
    public void The_outbox_and_jobs_have_no_switch_because_they_come_with_the_database()
    {
        var supported = TemplateCatalog.All.SelectMany(template => template.SupportedFlags).ToArray();

        var flags = BatterySelection.FeatureFlags;

        Assert.DoesNotContain("outbox", flags);
        Assert.DoesNotContain("jobs", flags);
        Assert.DoesNotContain("jobs", supported);
    }

    [Fact]
    public void Naming_a_language_turns_localization_on()
    {
        var named = new ServerBatteries { CultureList = "en,hu" };

        var normalized = named.Normalized();

        Assert.True(normalized.Localization);
        Assert.Equal(new[] { "en", "hu" }, normalized.Cultures);
    }

    [Fact]
    public void Localization_with_no_language_named_means_english()
    {
        var localized = new ServerBatteries { Localization = true };

        var normalized = localized.Normalized();

        Assert.Equal(new[] { "en" }, normalized.Cultures);
    }

    [Fact]
    public void An_empty_set_stays_empty()
    {
        var none = BatterySelection.BatteriesOf([]);

        var normalized = none.Normalized();

        Assert.Equal(new ServerBatteries(), normalized);
    }

    [Fact]
    public void Normalizing_twice_changes_nothing()
    {
        // GenerateServer normalizes on entry; a caller that already normalized must get the same result.
        var once = BatterySelection.ToBatteries(TemplateCatalog.Default, ["data"]);

        var twice = once.Normalized();

        Assert.Equal(once, twice);
    }

    [Fact]
    public void Every_flag_is_supported_by_some_template()
    {
        // A flag the schema accepts but no template takes would be a confusing hard error everywhere.
        var supported = TemplateCatalog.All.SelectMany(template => template.SupportedFlags).ToHashSet(StringComparer.Ordinal);

        var flags = BatterySelection.FeatureFlags;

        Assert.All(flags, flag => Assert.Contains(flag, supported));
    }
}
