using Rask.Core.Routing;

namespace Rask;

/// <summary>
///     A page that is an entry's form, opened in a flyout over its list at an address named after the entry:
///     <c>[Route("/companies/create"), Over&lt;CompaniesPage&gt;] public sealed partial class CompanyCreate : Flyout</c>.
///     Its <c>Render</c> is what the flyout holds; the flyout around it is the kit's (<c>Ui.Dialog.Flyout()</c>).
/// </summary>
/// <remarks>
///     <para>
///         The list is drawn under it with its own query. The cross, Escape and a press outside go back to the list's
///         address, and so does a submit its <c>Ui.Form</c> handed to the entry without a refusal; the list reads again
///         by itself. A refresh, the browser's back and a pasted link open it again.
///     </para>
///     <para>
///         Not Flux's, which has no pages that open over others: the owner's (2026-12-07). <see cref="Wide" /> makes it
///         wide, for a form with rows of fields; otherwise it keeps Flux's flyout width.
///     </para>
/// </remarks>
public abstract partial class Flyout : Component, IOverPage
{
    /// <summary>Whether the flyout is wide — <c>protected override bool Wide =&gt; true;</c> — for a form with rows.</summary>
    protected virtual bool Wide => false;

    /// <summary>Goes back to the list's address, the query kept: what the cross and a taken submit do.</summary>
    protected void Close() => OverRoutes.Close(GetType());

    Component IOverPage.Framed() =>
        Ui.Dialog.Key("ui-flyout").Flyout().Wide(Wide).Open(true).OnClose(Close)[this];

    void IOverPage.Close() => Close();
}
