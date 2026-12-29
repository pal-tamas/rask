using Rask.Site.E2E.Tests.Infrastructure;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     THE KEYBOARD RING (owner, 2026-11-10) on the showcase: Tab through every control of the kit's pages, on a desktop
///     and a phone, light and dark, and every ring is the app's accent and none of it is cut by a box around it — an app's ⋯
///     in a table's sticky last cell drew Safari's blue ring, cut by the table's scroll frame.
/// </summary>
/// <remarks>
///     One class per screen, scheme and half of the pages, so the eight walks — each over a minute long — run side by
///     side rather than one after another in one class: a whole walk was three minutes, the floor of its browser shard.
/// </remarks>
public abstract class UiKitKeyboardRingTests(WasmExampleAppFixture app, PlaywrightFixture pw, int width, bool dark, int half)
    : SharedSmokeTests(pw)
{
    // Every page whose controls take the keyboard: buttons, links, tabs, boxes, fields and triggers, a table with its
    // row menus, the nav lists and the app frame.
    private static readonly (string Slug, string Heading)[] Pages =
    [
        ("button", "Button"), ("tabs", "Tabs"), ("checkbox", "Checkbox"), ("radio", "Radio"), ("switch", "Switch"),
        ("select", "Select"), ("pillbox", "Pillbox"), ("table", "Table"), ("row-actions", "Row actions"),
        ("navlist", "Navlist"), ("navbar", "Navbar"), ("dropdown", "Dropdown"), ("pagination", "Pagination"),
        ("date-picker", "Date picker"), ("app-frame", "App layout"), ("input", "Input"), ("theming", "Theming"),
        ("color-picker", "Color picker"), ("slider", "Slider"), ("toggle", "Toggle"),
    ];

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    protected Task WalkEveryPageAsync(string testName) => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(width, width > 400 ? 900 : 844);
        var faults = new List<string>();
        var walked = 0;

        // The first half of the pages, or the second: every page is walked on every screen and scheme.
        var pages = half == 1 ? Pages[..(Pages.Length / 2)] : Pages[(Pages.Length / 2)..];
        foreach (var (slug, heading) in pages)
        {
            await OpenUiPageAsync(slug, heading);
            await KeyboardRing.SchemeAsync(Page, dark);
            var (found, stops) = await KeyboardRing.SweepAsync(Page);
            faults.AddRange(found.Select(f => $"{slug}: {f}"));
            walked += stops;
        }

        Assert.True(walked > 50, $"only {walked} stops were walked over {pages.Length} pages");
        Assert.True(faults.Count == 0, string.Join('\n', faults));
    }, testName);
}

public sealed class UiKitKeyboardRingDesktopLightFirstHalfTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : UiKitKeyboardRingTests(app, pw, 1280, dark: false, half: 1)
{
    [Fact]
    public Task Every_control_the_keyboard_reaches_on_the_first_half_of_the_pages_on_a_light_desktop_is_ringed_in_the_accent_and_nothing_cuts_the_ring() =>
        WalkEveryPageAsync(nameof(Every_control_the_keyboard_reaches_on_the_first_half_of_the_pages_on_a_light_desktop_is_ringed_in_the_accent_and_nothing_cuts_the_ring));
}

public sealed class UiKitKeyboardRingDesktopLightSecondHalfTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : UiKitKeyboardRingTests(app, pw, 1280, dark: false, half: 2)
{
    [Fact]
    public Task Every_control_the_keyboard_reaches_on_the_second_half_of_the_pages_on_a_light_desktop_is_ringed_in_the_accent_and_nothing_cuts_the_ring() =>
        WalkEveryPageAsync(nameof(Every_control_the_keyboard_reaches_on_the_second_half_of_the_pages_on_a_light_desktop_is_ringed_in_the_accent_and_nothing_cuts_the_ring));
}

public sealed class UiKitKeyboardRingDesktopDarkFirstHalfTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : UiKitKeyboardRingTests(app, pw, 1280, dark: true, half: 1)
{
    [Fact]
    public Task Every_control_the_keyboard_reaches_on_the_first_half_of_the_pages_on_a_dark_desktop_is_ringed_in_the_accent_and_nothing_cuts_the_ring() =>
        WalkEveryPageAsync(nameof(Every_control_the_keyboard_reaches_on_the_first_half_of_the_pages_on_a_dark_desktop_is_ringed_in_the_accent_and_nothing_cuts_the_ring));
}

public sealed class UiKitKeyboardRingDesktopDarkSecondHalfTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : UiKitKeyboardRingTests(app, pw, 1280, dark: true, half: 2)
{
    [Fact]
    public Task Every_control_the_keyboard_reaches_on_the_second_half_of_the_pages_on_a_dark_desktop_is_ringed_in_the_accent_and_nothing_cuts_the_ring() =>
        WalkEveryPageAsync(nameof(Every_control_the_keyboard_reaches_on_the_second_half_of_the_pages_on_a_dark_desktop_is_ringed_in_the_accent_and_nothing_cuts_the_ring));
}

public sealed class UiKitKeyboardRingPhoneLightFirstHalfTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : UiKitKeyboardRingTests(app, pw, 390, dark: false, half: 1)
{
    [Fact]
    public Task Every_control_the_keyboard_reaches_on_the_first_half_of_the_pages_on_a_light_phone_is_ringed_in_the_accent_and_nothing_cuts_the_ring() =>
        WalkEveryPageAsync(nameof(Every_control_the_keyboard_reaches_on_the_first_half_of_the_pages_on_a_light_phone_is_ringed_in_the_accent_and_nothing_cuts_the_ring));
}

public sealed class UiKitKeyboardRingPhoneLightSecondHalfTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : UiKitKeyboardRingTests(app, pw, 390, dark: false, half: 2)
{
    [Fact]
    public Task Every_control_the_keyboard_reaches_on_the_second_half_of_the_pages_on_a_light_phone_is_ringed_in_the_accent_and_nothing_cuts_the_ring() =>
        WalkEveryPageAsync(nameof(Every_control_the_keyboard_reaches_on_the_second_half_of_the_pages_on_a_light_phone_is_ringed_in_the_accent_and_nothing_cuts_the_ring));
}

public sealed class UiKitKeyboardRingPhoneDarkFirstHalfTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : UiKitKeyboardRingTests(app, pw, 390, dark: true, half: 1)
{
    [Fact]
    public Task Every_control_the_keyboard_reaches_on_the_first_half_of_the_pages_on_a_dark_phone_is_ringed_in_the_accent_and_nothing_cuts_the_ring() =>
        WalkEveryPageAsync(nameof(Every_control_the_keyboard_reaches_on_the_first_half_of_the_pages_on_a_dark_phone_is_ringed_in_the_accent_and_nothing_cuts_the_ring));
}

public sealed class UiKitKeyboardRingPhoneDarkSecondHalfTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : UiKitKeyboardRingTests(app, pw, 390, dark: true, half: 2)
{
    [Fact]
    public Task Every_control_the_keyboard_reaches_on_the_second_half_of_the_pages_on_a_dark_phone_is_ringed_in_the_accent_and_nothing_cuts_the_ring() =>
        WalkEveryPageAsync(nameof(Every_control_the_keyboard_reaches_on_the_second_half_of_the_pages_on_a_dark_phone_is_ringed_in_the_accent_and_nothing_cuts_the_ring));
}
