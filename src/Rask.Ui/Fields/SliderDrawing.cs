namespace Rask;

/// <summary>What a slider draws, bound or not: a thumb for each value, with the browser's own range input in it, as Base UI has one.</summary>
internal sealed partial class SliderDrawing(SliderTrack track, double[] values)
{
    internal string? Id { get; init; }

    internal string? Class { get; init; }

    internal IReadOnlyDictionary<string, string?>? Data { get; init; }

    internal IReadOnlyDictionary<string, string?>? Attributes { get; init; }

    /// <summary>What a screen reader hears of each thumb.</summary>
    internal IReadOnlyDictionary<string, string?> Names { get; init; } = Pairs.None;

    internal string? Posts { get; init; }

    internal Func<int, HTMLInputElement<string>, HTMLInputElement<string>> Hears { get; init; } = static (_, input) => input;

    private double[] Values => values;

    private (string, string?) Way => ("orientation", track.Vertical ? "vertical" : "horizontal");

    private (string, string?) Off => Pairs.When(track.Off, "disabled", "");

    private T Box<T>(T element, string? slot, string? look)
        where T : Element => Kit.Said(Kit.Given(element, Attributes), slot, Kit.Joined(look, Class, " "), [], Data);

    // Where the filled part and each thumb stand, 0 to 1. The browser goes on writing them (rask-hooks/slider.ts).
    private HTMLDivElement Root(HTMLDivElement root) => root.Style(track.Stands(values))
        .Data(Pairs.Of(Way, Off, ("rask-slider", SliderTrack.Text(track.Min) + " " + SliderTrack.Text(track.Max) + " 0")));

    private HTMLDivElement Control(HTMLDivElement control) => control.Data(Pairs.Of(Way, Off));

    private HTMLDivElement Track(HTMLDivElement rail) => rail.Data(Pairs.Of(Way));

    private HTMLDivElement Indicator(HTMLDivElement fill) => fill.Class("ui-slider-fill").Data(Pairs.Of(Way));

    private static HTMLDivElement Thumb(HTMLDivElement thumb, int index) => thumb.Key(index).Class("ui-slider-at").Style(string.Create(CultureInfo.InvariantCulture, $"position:absolute;--at:var(--at-{index})"));

    private HTMLInputElement<string> InThumb(int index) => Hears(index, Markup.Input.Value(SliderTrack.Text(values[index]))).Type(InputType.Range)
        .Id(index == 0 ? Id : Id + "-" + (index + 1).ToString(CultureInfo.InvariantCulture)).Name(Posts)
        .Min(SliderTrack.Text(track.Min)).Max(SliderTrack.Text(track.Max)).Step(SliderTrack.Text(track.Step)).Disabled(track.Off).Aria(Said(index)).Data("rask-slider-thumb", "");

    // Two thumbs are told apart by which end each is.
    private Dictionary<string, string?> Said(int index) => (values.Length, index) switch
    {
        (2, 0) => Pairs.With(Names, ("valuetext", RaskStrings.Get(RaskString.SliderRangeStart, "{0} start range", SliderTrack.Text(values[index])))),
        (2, _) => Pairs.With(Names, ("valuetext", RaskStrings.Get(RaskString.SliderRangeEnd, "{0} end range", SliderTrack.Text(values[index])))),
        _ => Pairs.With(Names),
    };
}
