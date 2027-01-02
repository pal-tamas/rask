namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Accordion</c>: headings that open what stands under them, one at a time unless <see cref="Multiple" />.</para>
///     <para><b>Usage</b></para>
///     <para>
///         Its items are the browser's own <c>&lt;details&gt;</c>: they open without a round trip and before the page is live, and find-in-page
///         opens the one that holds the words.
///     </para>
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

    private Component Scoped(Component drawn) => Context.Provide(new AccordionScope(_open, Multiple == true ? null : _own ??= "ui-accordion-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture)))[drawn];
}
