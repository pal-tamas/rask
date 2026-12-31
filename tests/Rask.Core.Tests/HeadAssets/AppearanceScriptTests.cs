using System.Text.Json;
using Rask.Core.Components;
using Rask.TestSupport;

namespace Rask.Core.Tests.HeadAssets;

/// <summary>
///     What <c>AppearanceScript</c> does to <c>&lt;html&gt;</c> and <c>localStorage</c>.
/// </summary>
/// <remarks>
///     The script is run, not read: <c>AppearanceScriptFixture.ts</c> executes it in-process on Jint against a stub
///     document. <c>DarkModeTests</c> covers the same ground in a browser.
/// </remarks>
public sealed class AppearanceScriptTests
{
    private const string Key = "rask.appearance";

    [Theory]
    [InlineData("dark", false, true)]
    [InlineData("dark", true, true)]
    [InlineData("light", true, false)]
    [InlineData("light", false, false)]
    [InlineData("system", true, true)]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    public void The_stored_appearance_decides_and_without_one_the_operating_system_does(
        string? stored, bool osDark, bool dark)
    {
        var scenario = new { key = Key, stored, osDark, steps = Array.Empty<object>() };

        var html = Play(scenario);

        Assert.Equal(dark, html.GetProperty("darkClass").GetBoolean());
        Assert.Equal(dark, html.GetProperty("dark").GetBoolean());
        Assert.Equal(dark ? "dark" : "light", html.GetProperty("colorScheme").GetString());
    }

    [Theory]
    [InlineData("dracula")]
    [InlineData("DARK")]
    [InlineData("dark ")]
    [InlineData("true")]
    [InlineData("")]
    public void Only_the_exact_words_are_a_choice(string stored)
    {
        var scenario = new { key = Key, stored, osDark = false, steps = Array.Empty<object>() };

        var html = Play(scenario);

        Assert.False(html.GetProperty("darkClass").GetBoolean());
        Assert.Equal("system", html.GetProperty("appearance").GetString());
        Assert.Equal(JsonValueKind.Null, html.GetProperty("dataTheme").ValueKind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_scheme_is_the_dark_class_alone_with_no_theme_attribute(bool osDark)
    {
        var scenario = new { key = Key, stored = (string?)null, osDark, steps = Array.Empty<object>() };

        var html = Play(scenario);

        Assert.Equal(osDark, html.GetProperty("darkClass").GetBoolean());
        Assert.Equal(JsonValueKind.Null, html.GetProperty("dataTheme").ValueKind);
    }

    [Fact]
    public void Setting_dark_stores_the_word_and_setting_system_stores_nothing()
    {
        var toDark = new { key = Key, stored = (string?)null, osDark = false, steps = new object[] { new { dark = true } } };
        var toSystem = new { key = Key, stored = "dark", osDark = false, steps = new object[] { new { appearance = "system" } } };

        var darkened = Play(toDark);
        var followed = Play(toSystem);

        Assert.Equal("dark", darkened.GetProperty("stored").GetString());
        Assert.True(darkened.GetProperty("darkClass").GetBoolean());
        Assert.Equal(JsonValueKind.Null, followed.GetProperty("stored").ValueKind);
        Assert.False(followed.GetProperty("darkClass").GetBoolean());
    }

    [Fact]
    public void Setting_an_unknown_appearance_means_system()
    {
        var scenario = new { key = Key, stored = "dark", osDark = false, steps = new object[] { new { appearance = "dracula" } } };

        var html = Play(scenario);

        Assert.Equal("system", html.GetProperty("appearance").GetString());
        Assert.Equal(JsonValueKind.Null, html.GetProperty("stored").ValueKind);
    }

    [Fact]
    public void System_follows_the_operating_system_when_it_changes_and_a_choice_does_not()
    {
        var following = new { key = Key, stored = (string?)null, osDark = false, steps = new object[] { new { os = true } } };
        var chosen = new { key = Key, stored = "light", osDark = false, steps = new object[] { new { os = true } } };

        var system = Play(following);
        var light = Play(chosen);

        Assert.True(system.GetProperty("darkClass").GetBoolean());
        Assert.False(light.GetProperty("darkClass").GetBoolean());
    }

    [Fact]
    public void A_morph_that_strips_the_class_gets_it_back_and_the_earlier_hook_still_runs()
    {
        var scenario = new { key = Key, stored = "dark", osDark = false, steps = new object[] { new { morph = true } } };

        var html = Play(scenario);

        Assert.True(html.GetProperty("darkClass").GetBoolean());
        Assert.True(html.GetProperty("earlierHookRan").GetBoolean());
    }

    [Fact]
    public void Another_tab_changing_the_appearance_is_followed()
    {
        var scenario = new { key = Key, stored = (string?)null, osDark = false, steps = new object[] { new { otherTab = "dark" } } };

        var html = Play(scenario);

        Assert.True(html.GetProperty("darkClass").GetBoolean());
        Assert.Equal("dark", html.GetProperty("appearance").GetString());
    }

    [Fact]
    public void The_toggle_still_works_when_storage_is_unavailable()
    {
        var scenario = new
        {
            key = Key,
            stored = (string?)null,
            osDark = false,
            storageThrows = true,
            steps = new object[] { new { dark = true } },
        };

        var html = Play(scenario);

        Assert.True(html.GetProperty("darkClass").GetBoolean());
    }

    [Fact]
    public void A_storage_key_of_its_own_is_the_one_read()
    {
        var scenario = new { key = "shop.appearance", stored = "dark", osDark = false, steps = Array.Empty<object>() };

        var html = Play(scenario, AppearanceScript.Js("shop.appearance"));

        Assert.True(html.GetProperty("darkClass").GetBoolean());
    }

    [Theory]
    [InlineData("a'b")]
    [InlineData("a\\b")]
    [InlineData("</script>")]
    [InlineData("")]
    public void A_storage_key_that_could_leave_its_string_literal_is_refused(string key)
    {
        var script = Markup.AppearanceScript.StorageKey(key);

        var render = () => script.ToHtml();

        Assert.Throws<ArgumentException>(render);
    }

    [Fact]
    public void It_renders_one_inline_script_with_no_event_handler()
    {
        var script = Markup.AppearanceScript;

        var html = script.ToHtml();

        Assert.StartsWith("<script data-rask-appearance=\"\">", html, StringComparison.Ordinal);
        Assert.EndsWith("</script>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-on", html, StringComparison.Ordinal);
    }

    private static JsonElement Play(object scenario, string? script = null) =>
        ScriptFixture.Run("AppearanceScriptFixture", script ?? AppearanceScript.Js(Key), JsonSerializer.Serialize(scenario));
}
