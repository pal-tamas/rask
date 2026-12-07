namespace Rask.Core.Routing;

/// <summary>
///     A page that opens over a list (<see cref="OverAttribute{TList}" />): how it frames itself — the kit's flyout — and
///     how it closes. Rask.Ui's <c>Flyout</c> is the one.
/// </summary>
internal interface IOverPage
{
    /// <summary>The page in its frame, open: drawn after the list it opens over.</summary>
    Component Framed();

    /// <summary>Goes back to the list's address.</summary>
    void Close();
}
