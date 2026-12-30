namespace Rask;

/// <summary>A slider as it is drawn, bound or not: the track, what is filled of it, and a thumb for each value with the browser's own range input inside.</summary>
internal sealed record SliderTrack(double Min, double Max, double Step, bool Vertical, bool Off)
{
    private static string Text(double value) => Exact(value).ToString("0.############", CultureInfo.InvariantCulture);

    /// <summary>The decimal the number is written as: 0.3, not the nearest a double holds.</summary>
    internal static decimal Exact(double value) => decimal.Parse(value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);

    private double Part(double value) => Max > Min ? Math.Clamp((value - Min) / (Max - Min), 0, 1) : 0;

    // Kept on the scale and in order, as the browser keeps what is dragged.
    internal double[] Kept(IEnumerable<double> values) => [.. values.Select(value => Math.Clamp(value, Min, Max)).Order()];

    /// <summary>Where the filled part and each thumb stand, 0 to 1. The browser goes on writing them (rask-hooks/slider.ts).</summary>
    private string Stands(double[] values) =>
        "--from:" + (values.Length > 1 ? Text(Part(values[0])) : "0") + ";--to:" + Text(Part(values[^1])) + string.Concat(values.Select((value, at) => string.Create(CultureInfo.InvariantCulture, $";--at-{at}:") + Text(Part(value))));

    internal HTMLDivElement Draw(double[] values, string? id, string? own, IReadOnlyDictionary<string, string?>? aria, IReadOnlyDictionary<string, string?>? data, IReadOnlyDictionary<string, string?> names,
        string? posts, Func<int, HTMLInputElement<string>, HTMLInputElement<string>> hears)
    {
        (string, string?) way = ("orientation", Vertical ? "vertical" : "horizontal");
        (string, string?) off = Pairs.When(Off, "disabled", "");
        return (HTMLDivElement)Markup.Div.Class(UiLook.Slider, own).Style(Stands(values)).Aria(aria)
            .Data(Pairs.With(data, ("slot", "slider"), way, off, ("rask-slider", Text(Min) + " " + Text(Max) + " 0")))[
            Markup.Div.Class(UiLook.Slider2).Data(Pairs.Of(way, off))[
                Markup.Div.Class(UiLook.SliderTrack).Data(("slot", "slider-track"), way)[Markup.Div.Class("ui-slider-fill", UiLook.SliderRange).Data(("slot", "slider-range"), way)],
                values.Select((value, at) => Markup.Div.Key(at).Class("ui-slider-seat").Style(string.Create(CultureInfo.InvariantCulture, $"--at:var(--at-{at})"))[
                    Markup.Div.Class(UiLook.SliderThumb).Data("slot", "slider-thumb")[
                        hears(at, Markup.Input.Value(Text(value))).Type(InputType.Range).Id(at == 0 ? id : id + "-" + (at + 1).ToString(CultureInfo.InvariantCulture)).Name(posts)
                            .Min(Text(Min)).Max(Text(Max)).Step(Text(Step)).Disabled(Off).Aria(Said(names, values, at)).Data("rask-slider-thumb", "")
                    ]
                ])
            ]
        ];
    }

    // Two thumbs are told apart by which end each is.
    private static Dictionary<string, string?> Said(IReadOnlyDictionary<string, string?> names, double[] values, int at) => (values.Length, at) switch
    {
        (2, 0) => Pairs.With(names, ("valuetext", RaskStrings.Get(RaskString.SliderRangeStart, "{0} start range", Text(values[at])))),
        (2, _) => Pairs.With(names, ("valuetext", RaskStrings.Get(RaskString.SliderRangeEnd, "{0} end range", Text(values[at])))),
        _ => Pairs.With(names),
    };
}
