namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Slider</c>: a number picked along a track, or several. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</para>
///     <para><b>Usage</b></para>
///     <para>Where it is not bound the browser keeps where it stands, and a plain form posts it under its <c>Name</c>.</para>
/// </remarks>
public sealed partial class UiSlider : UiPlain
{
    private string? _own;
    private double[]? _values;

    /// <summary>The least it can be; 0 when unset.</summary>
    public double? Min { get; set; }

    /// <summary>The most it can be; 100 when unset.</summary>
    public double? Max { get; set; }

    /// <summary>How far apart its values are; 1 when unset.</summary>
    public double? Step { get; set; }

    /// <summary>Whether it lies or stands.</summary>
    public Ui.SliderOrientation? Orientation { get; set; }

    /// <summary>Where its thumbs stand at first, one for each.</summary>
    /// <param name="values">The values.</param>
    public UiSlider Value(params double[] values)
    {
        _values = values;
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.Slider.Bind(bind).Id(Id).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Disabled(Disabled).Min(Min).Max(Max).Step(Step).Orientation(Orientation);

    /// <inheritdoc />
    protected override Component? Render()
    {
        var track = new SliderTrack(Min ?? 0, Max ?? 100, Step ?? 1, Orientation is Ui.SliderOrientation.Vertical, Disabled == true);
        var id = Id ?? (_own ??= "ui-slider-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture));
        return new SliderDrawing(track, track.Kept(_values ?? [track.Min, track.Max])) { Id = id, Class = Class, Data = Data, Attributes = Attributes, Names = Aria ?? Pairs.None, Posts = Name }.Drawn();
    }
}
