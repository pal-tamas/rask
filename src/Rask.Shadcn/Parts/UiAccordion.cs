namespace Rask.Shadcn;

/// <summary>shadcn's <c>Accordion</c>: headings that open what stands under them, one at a time unless <see cref="Multiple" />.</summary>
/// <remarks>
///     Its items are the browser's own <c>&lt;details&gt;</c>: they open without a round trip and before the page is live, and find-in-page
///     opens the one that holds the words.
/// </remarks>
public sealed partial class UiAccordion : UiBlock
{
    private string? _own;
    private string[] _open = [];

    /// <summary>Whether several may be open at a time.</summary>
    public bool? Multiple { get; set; }

    /// <summary>The items open at first, by their <c>Value</c>.</summary>
    /// <param name="open">Their values.</param>
    public UiAccordion Value(params string[] open)
    {
        _open = open;
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        Box("accordion", Look.Accordion)[
            Context.Provide(new AccordionScope(_open, Multiple == true ? null : _own ??= "ui-accordion-" + UiInstanceCounter.Next().ToString(CultureInfo.InvariantCulture)))[Children ?? []]
        ];
}
