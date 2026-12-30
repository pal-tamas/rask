using System.Globalization;
using System.Text.Json;
using Rask.TestSupport;

namespace Rask.OldTests.Components;

/// <summary>
///     One case table, two copies of Flux's colour arithmetic: <c>rask-hooks/color.ts</c>, which the picker moves in the
///     browser, is held case by case to <see cref="UiColorValue" />, which writes the page's first paint and reads what
///     the page is sent — the colour read from channels, from HSV and from the browser's computed text, and written in
///     every format.
/// </summary>
/// <remarks>
///     The C# owns the table and its answers; <c>ColorMatrixFixture.ts</c> runs the same cases through the TypeScript
///     on Jint. A case's answer is the HSV read (where one is read) to the last bit, then the colour in each
///     <see cref="Ui.ColorPickerFormat" /> under the name <c>data-rask-color</c> gives it, then its CSS and its hex.
/// </remarks>
public sealed class ColorScriptMatrixTests
{
    private const string Fixture = "ColorMatrixFixture";

    // Both ends, a half either side of a step, and the halves between them — where a rounding that goes another way shows.
    private static readonly double[] Channels = [0, 0.5, 1, 127.5, 128, 254.5, 255];

    // None, a half of a hundredth either side, and whole.
    private static readonly double[] Alphas = [0, 0.004, 0.005, 0.125, 0.335, 0.5, 0.994, 0.995, 1];

    // Each sixth's edges, a hair inside them, a full turn, and no hue at all (NaN, which JSON writes as null).
    private static readonly double?[] Hues = [0, 0.5, 59.99, 60, 119.5, 120, 180, 239.999, 240, 300, 359.5, 359.99, 360, null];

    private static readonly double[] Percents = [0, 0.2, 0.5, 50, 99.5, 99.8, 100];

    // The old syntaxes Flux reads right, and the wide-gamut ones it reads as channels (UiColorText), with a channel
    // missing, an alpha past one, and a hue past a turn.
    private static readonly string[] Texts =
    [
        "#000", "#fff", "#bada55", "#BADA5580", "#abc", "#f008", "#ffffff00", "#00000080", "rgb(1,2,3)",
        "rgba(1,2,3,.5)", "rgb(300 -5 12.6)", "rgb(50% 20% 10%)", "rgb(12.5 12.4 0.5)", "rgb(none 2 3)",
        "rgb(127.5 127.5 127.5)", "rgb(128 0 255 / 0.505)", "rgb(0 0 0 / 0)", "hsl(120 50% 50%)", "hsla(120, 50%, 50%, 0.5)",
        "hsl(0.5turn 100% 50%)", "hsl(359.6 33.3% 66.6%)", "hsl(360 100% 50%)", "hsl(0 0% 100%)", "hsl(240 100% 0.4%)",
        "hwb(120 10% 20%)", "hwb(120 60% 60%)", "rebeccapurple", "transparent", "oklch(0.7 0.1 200)",
        "oklch(0.7 0.1 200 / 0.5)", "oklch(0.7 0.1 -30)", "oklch(0.7 0.1 400)", "oklch(0.7 none 200)",
        "oklch(0.123456789 0.3 29.9999)", "color(display-p3 1 0 0)", "lab(50 -40 30)",
    ];

    private static readonly Ui.ColorPickerFormat[] Formats = Enum.GetValues<Ui.ColorPickerFormat>();

    [Fact]
    public void The_browser_reads_and_writes_every_colour_of_three_channels_as_the_server_does()
    {
        var cases = ChannelCases();

        var answers = ScriptFixture.Run(Fixture, "channels", ScriptMatrix.Inputs(cases), FormatNames());

        var drift = ScriptMatrix.Drift(cases, answers);
        Assert.True(drift.Count == 0, ScriptMatrix.Report(cases, drift));
    }

    [Fact]
    public void The_browser_writes_every_position_of_the_area_and_the_sliders_as_the_server_does()
    {
        var cases = HsvCases();

        var answers = ScriptFixture.Run(Fixture, "hsv", ScriptMatrix.Inputs(cases), FormatNames());

        var drift = ScriptMatrix.Drift(cases, answers);
        Assert.True(drift.Count == 0, ScriptMatrix.Report(cases, drift));
    }

    [Fact]
    public void The_browser_reads_the_computed_text_of_every_colour_as_the_server_reads_the_colour()
    {
        var cases = ComputedCases();

        var answers = ScriptFixture.Run(Fixture, "computed", ScriptMatrix.Inputs(cases), FormatNames());

        var drift = ScriptMatrix.Drift(cases, answers);
        Assert.Equal(Texts.Length, cases.Count);
        Assert.True(drift.Count == 0, ScriptMatrix.Report(cases, drift));
    }

    private static string FormatNames() => JsonSerializer.Serialize(Formats.Select(UiColorPickerMarks.FormatName));

    private static List<ScriptMatrix.Case> ChannelCases() =>
    [
        .. from r in Channels
           from g in Channels
           from b in Channels
           from a in new[] { 1, 0.5 }
           select Read(string.Create(CultureInfo.InvariantCulture, $"rgb {r} {g} {b} / {a}"), new { r, g, b, a }, UiColorValue.FromRgb(r, g, b, a)),
        .. Alphas.Select(a => Read(string.Create(CultureInfo.InvariantCulture, $"rgb 186 218 85 / {a}"), new { r = 186d, g = 218d, b = 85d, a }, UiColorValue.FromRgb(186, 218, 85, a))),
    ];

    private static List<ScriptMatrix.Case> HsvCases() =>
    [
        .. from h in Hues
           from s in Percents
           from v in Percents
           select Written(string.Create(CultureInfo.InvariantCulture, $"hsv {h ?? double.NaN} {s} {v}"), new { h, s, v, a = 1d }, new UiColorValue(h ?? double.NaN, s, v, 1)),
        .. Alphas.Select(a => Written(string.Create(CultureInfo.InvariantCulture, $"hsv 74 61 85 / {a}"), new { h = (double?)74, s = 61d, v = 85d, a }, new UiColorValue(74, 61, 85, a))),
    ];

    // The browser hands the script its computed text, and UiColorComputed writes that text for the server.
    private static List<ScriptMatrix.Case> ComputedCases() =>
    [
        .. Texts.Select(text =>
        {
            var computed = UiColorComputed.Of(text)!;
            Assert.True(UiColorValue.TryParse(text, out var color), $"\"{text}\" is a colour");
            return Read($"\"{text}\" computed \"{computed}\"", new { computed }, color);
        }),
    ];

    // A colour read: its HSV to the last bit, then as it is written.
    private static ScriptMatrix.Case Read(string name, object input, UiColorValue color) =>
        new(name, input, [
            ScriptMatrix.Number(color.Hue), ScriptMatrix.Number(color.Saturation),
            ScriptMatrix.Number(color.Brightness), ScriptMatrix.Number(color.Alpha), .. Writing(color),
        ]);

    private static ScriptMatrix.Case Written(string name, object input, UiColorValue color) => new(name, input, Writing(color));

    private static List<string> Writing(UiColorValue color) => [.. Formats.Select(color.Format), color.Css, color.Hex];
}
