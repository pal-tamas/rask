namespace Rask.Core.Routing;

/// <summary>
///     Opens the page over the list <typeparamref name="TList" /> — an entry's form in a flyout at an address named after
///     the entry: <c>[Route("/companies/create"), Over&lt;CompaniesPage&gt;]</c>. The list is drawn under it with its own
///     query, and closing it, or a submit the entry took, goes back to the list's address.
/// </summary>
/// <remarks>
///     <para>
///         The template is written as the list's is, and starts with it: <c>/companies/{Id}/update</c> over
///         <c>/companies</c>. A refresh, the browser's back and a pasted link open it again over the list; the list is the
///         same page instance whether the flyout is open or not, so opening it reloads nothing.
///     </para>
///     <para>
///         <c>Routes.CompanyCreate()</c> written on the list — or on another page over it — keeps the query the list
///         stands at, so closing finds the list as the reader left it. The page itself is a <c>Flyout</c> (Rask.Ui).
///     </para>
/// </remarks>
/// <typeparam name="TList">The page it opens over.</typeparam>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class OverAttribute<TList> : Attribute, IOverList
    where TList : Component
{
    Type IOverList.List => typeof(TList);
}

// What the router reads off an Over<TList> without knowing TList.
internal interface IOverList
{
    Type List { get; }
}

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
