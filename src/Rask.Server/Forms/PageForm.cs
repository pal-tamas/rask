namespace Rask.Server.Forms;

/// <summary>One form with a handler as a page drew it.</summary>
/// <param name="Submit">The id of its submit's handler.</param>
/// <param name="Inside">Where its content begins in the page's markup: right behind its opening tag.</param>
/// <param name="Controls">Its controls, in the order of the page.</param>
internal sealed record PageForm(string Submit, int Inside, IReadOnlyList<PageControl> Controls)
{
    /// <summary>What tells it from every other form, the same on every host; null for one the browser can't send alone, or that can't be told apart.</summary>
    internal UInt128? Place { get; init; }

    /// <summary>The same without the words around it; null where two forms have one look.</summary>
    internal UInt128? Look { get; init; }
}
