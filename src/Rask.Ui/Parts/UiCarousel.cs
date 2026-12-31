namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Carousel</c>: slides the reader moves through, with a finger, the mouse, its two buttons or the arrow keys.</para>
///     <para><b>Options</b></para>
///     <para>
///         <c>.Align</c> says where a slide comes to rest, <c>.Loop</c> that the first comes after the last. Several slides are seen at once where a class
///         makes them narrower: <c>Ui.CarouselItem.Class("basis-1/3")</c>.
///     </para>
///     <para><b>API</b></para>
///     <para><c>.OnSelect</c> tells the page which slide is shown and how many there are, once at first and then whenever it changes.</para>
///     <para><b>Plugins</b></para>
///     <para>
///         <c>.Autoplay(2000)</c> goes on to the next slide every two seconds. It waits while the pointer is over the carousel, stops once a slide is pressed
///         or focused, and never starts for a reader who asked for less motion.
///     </para>
/// </remarks>
public sealed partial class UiCarousel : UiBlock
{
    /// <summary>Whether its slides lie beside each other, or, <c>Vertical</c>, one under another.</summary>
    public Ui.CarouselOrientation? Orientation { get; set; }

    /// <summary>Where a slide that is narrower than the carousel comes to rest. <c>Center</c> when unset; neither end is ever left empty.</summary>
    public Ui.Align? Align { get; set; }

    /// <summary>Whether the first slide comes after the last one, and the last before the first.</summary>
    public bool? Loop { get; set; }

    /// <summary>After how many milliseconds it goes on by itself. It stays where it is when unset.</summary>
    public int? Autoplay { get; set; }

    /// <summary>Runs when another slide is shown, and once at first.</summary>
    public Callback<Ui.CarouselApi> OnSelect { get; set; }

    private string Way => Orientation == Ui.CarouselOrientation.Vertical ? "vertical" : "horizontal";

    private HTMLDivElement Root(HTMLDivElement box) => box.Data(Pairs.Of(
        ("rask-slides", Way),
        ("rask-slides-align", Align switch { Ui.Align.Start => "start", Ui.Align.End => "end", _ => "center" }),
        Pairs.When(Loop == true, "rask-slides-loop", ""),
        Pairs.When(Autoplay is > 0, "rask-slides-autoplay", Autoplay?.ToString(CultureInfo.InvariantCulture))));

    private Component Scoped(Component drawn) => Context.Provide(new CarouselScope(Way))[drawn];

    private IEnumerable<Component?> Inside(IEnumerable<Component?> children) => OnSelect.HasValue
        ? children.Append(Input.Value(string.Empty).Type(InputType.Hidden).Data(("rask-slides-said", ""), ("rask-unguarded", "")).OnChange(new Callback<string>(Said)))
        : children;

    // "<which> <of how many>", if that is what a browser sends.
    private async Task Said(string said)
    {
        if (said.Split(' ') is [var which, var many] && int.TryParse(which, CultureInfo.InvariantCulture, out var at) && int.TryParse(many, CultureInfo.InvariantCulture, out var count) && at >= 0 && at < count)
        {
            await OnSelect.Invoke(new(at, count));
        }
    }
}
