namespace Rask.Server.Forms;

/// <summary>A form of a page that a browser can send alone.</summary>
/// <param name="Submit">The id of its submit's handler.</param>
/// <param name="Place">What tells it from every other form, with the words around it, the same on every host.</param>
/// <param name="Look">The same without the words.</param>
internal sealed record PageForm(string Submit, UInt128 Place, UInt128 Look)
{
    /// <summary>Its controls, in the order of the page; none where the page was drawn to be read and not to be filled.</summary>
    internal IReadOnlyList<PageControl> Controls { get; init; } = [];
}
