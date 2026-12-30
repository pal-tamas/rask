namespace Rask;

/// <summary>shadcn's <c>Slider</c> over a member: a number, or an array of them with a thumb for each.</summary>
/// <remarks>The thumb follows the pointer in the browser, and the member hears where it is let go; with <c>Live</c>, every step on the way.</remarks>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiSlider")]
public sealed partial class UiBoundSlider<T> : UiBound<T>
{
    private T? _own;
    private bool _kept;

    /// <inheritdoc cref="UiSlider.Min" />
    public double? Min { get; set; }

    /// <inheritdoc cref="UiSlider.Max" />
    public double? Max { get; set; }

    /// <inheritdoc cref="UiSlider.Step" />
    public double? Step { get; set; }

    /// <inheritdoc cref="UiSlider.Orientation" />
    public Ui.SliderOrientation? Orientation { get; set; }

    /// <summary>Its <c>aria-*</c>: a name where no field around it gives one.</summary>
    public IReadOnlyDictionary<string, string?>? Aria { get; set; }

    /// <summary>Whether the member hears every step of a thumb on its way.</summary>
    public bool? Live { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    // The ends its rule gives the member, where none are said.
    private FieldShape? Rule => Bind is { } bind ? RaskValidation.ShapeOf(ExpressionAccessor.Parse(bind)) : null;

    private SliderTrack Track => new(Min ?? (double?)Rule?.Min ?? 0, Max ?? (double?)Rule?.Max ?? 100, Step ?? 1, Orientation is Ui.SliderOrientation.Vertical, IsLocked);

    /// <inheritdoc />
    protected override Component? Render() =>
        new SliderDrawing(Track, Held())
        {
            Id = Bind is null && Id is null ? null : ControlId, Class = Class, Names = Pairs.With(Aria, [.. Names().Select(static n => (n.Key, n.Value))]), Posts = DrawnDisabled.PostsUnder(null, Bind),
            Hears = (at, input) => Live == true ? input.OnInput((string text) => Move(at, text)) : input.OnChange((string text) => Move(at, text)),
        }.Drawn();

    private double[] Held() => Track.Kept((object?)(_kept ? _own : Current()) switch
    {
        null => [Track.Min],
        System.Collections.IEnumerable several => several.Cast<object>().Select(static value => Convert.ToDouble(value, CultureInfo.InvariantCulture)),
        var one => [Convert.ToDouble(one, CultureInfo.InvariantCulture)],
    });

    // A thumb never passes its neighbours, whatever is sent.
    private Task Move(int at, string text)
    {
        var values = Held();
        if (IsLocked || at >= values.Length || !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var to))
        {
            return Task.CompletedTask;
        }

        var (least, most) = (at > 0 ? values[at - 1] : Track.Min, at < values.Length - 1 ? values[at + 1] : Track.Max);
        values[at] = Math.Clamp(to, least, most);
        return Take(Written(values));
    }

    // Nobody else keeps it: neither a member nor the page.
    private Task Take(T value)
    {
        if (Bind is not null || OnChange.HasValue)
        {
            return Commit(value);
        }

        (_own, _kept) = (value, true);
        return Task.CompletedTask;
    }

    private static T Written(double[] values)
    {
        var type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        object written = type switch
        {
            _ when type == typeof(int[]) => Array.ConvertAll(values, static value => (int)Math.Round(value)),
            _ when type == typeof(double[]) => values,
            _ when type == typeof(decimal[]) => Array.ConvertAll(values, SliderTrack.Exact),
            _ when type.IsPrimitive || type == typeof(decimal) => Convert.ChangeType(SliderTrack.Exact(values[0]), type, CultureInfo.InvariantCulture),
            _ => throw new InvalidOperationException($"Ui.Slider holds a number, or an int[], double[] or decimal[]; not a {typeof(T).Name}."),
        };
        return (T)written;
    }
}
