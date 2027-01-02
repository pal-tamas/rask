using Rask.Core.Routing;

namespace Rask.Core;

/// <summary>
///     Sends the reader on, from a button, a submit or a page that is not for them. A page of the app is gone to by its route,
///     <c>Routes.OrderPage(id).Go()</c>; <c>Go</c> is for what is no page of the app, and for the query from outside the page.
/// </summary>
/// <remarks>
///     <para>
///         A move adds a stop for the Back button, unless it changes the query alone: then a search leaves none at every letter.
///         <c>.Replacing()</c> and <c>.Pushing()</c> say otherwise. The new page is at its top; Back returns to where the reader was.
///     </para>
///     <para>
///         A page moves its own query by setting its <c>[QueryParam]</c>: <c>Page++</c>. That leaves no stop for the Back button.
///     </para>
///     <para><b>A page that is not for this reader</b></para>
///     <para>
///         The same call in <c>OnMount</c> or <c>OnUpdated</c> is a redirect: a <c>302</c> on the first request, and Back does not
///         return to it. Before the first <c>await</c> the reader sees nothing of the page. For signed-in and signed-out readers write
///         <c>[Authorize]</c> and <c>[Guest]</c> instead. Two pages that send the reader to each other end in an error after ten.
///     </para>
///     <para><b>What the reader sees while it loads</b></para>
///     <para>
///         The new page is shown at once and its data follows, so say what stands there meanwhile. On the page itself nothing changes
///         until the handler is done and what it asked for is read, 150 ms at most: a page number and its rows change together.
///     </para>
///     <para><b>Where the reader is</b></para>
///     <para>
///         <c>RouteState</c>, taken in the constructor, has the <c>Path</c>, the <c>Query</c> and the <c>Title</c> of the page shown. A
///         part of the app outside the page, a header, draws itself again when it subscribes:
///     </para>
///     <code><![CDATA[
/// public sealed partial class WhereAmI(RouteState route) : Component
/// {
///     protected override async Task OnMount() => route.Changed += StateHasChanged;
///
///     protected override async Task OnUnmount() => route.Changed -= StateHasChanged;
///
///     protected override Component? Render() => Span[route.Path];
/// }
///     ]]></code>
///     <para><b>The common mistake</b></para>
///     <para>
///         <c>Go.To</c> with an address from the query string. <c>Go.Out</c> and a <c>returnUrl</c> take a path of this site only; pass
///         what a visitor may have written through <c>LocalUrl.Sanitize</c> first.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// [Route("/orders")]
/// public sealed partial class OrdersPage : Component
/// {
///     [QueryParam] public int Page { get; set; } = 1;
///
///     protected override Component? Render() =>
///     [
///         P[$"Page {Page}"],
///         Button.OnClick(() => Page++)["Next"],
///         Button.OnClick(() => Go.Without())["First"],
///         Button.OnClick(() => Routes.OrderPage(7).Go())["Order 7"]
///     ];
/// }
///
/// [Route("/orders/{Id}")]
/// public sealed partial class OrderPage : Component
/// {
///     public int Id { get; set; }
///
///     protected override Task OnMount()
///     {
///         if (Id < 1)
///         {
///             Routes.OrdersPage().Go();
///         }
///
///         return Task.CompletedTask;
///     }
///
///     protected override Component? Render() => H1[$"Order {Id}"];
/// }
///     ]]></code>
/// </example>
/// <page address="navigation" title="Moving the reader" group="Frontend" order="6" steps="none" members="Go" description="Move a reader from C#: go to a page by its route, change the query, redirect as a page opens, and know what Back does after each move." search="Navigate and redirect in C#: routes, query, Back" />
public static class Go
{
    /// <summary>Goes to <paramref name="path" />, dropping the current query.</summary>
    /// <param name="path">Where to go: <c>"/users/42"</c>.</param>
    /// <returns>The step that makes it replace the current history entry: <c>Go.To("/login").Replacing()</c>.</returns>
    /// <exception cref="InvalidOperationException">Called with no session handling an event or mounting a page.</exception>
    public static GoTo To(string path)
    {
        var navigator = Navigator.RequireCurrent();
        navigator.NavigateTo(path);
        return new GoTo(navigator);
    }

    /// <summary>Goes to <paramref name="path" /> with <paramref name="query" /> as its whole query.</summary>
    /// <param name="path">Where to go.</param>
    /// <param name="query">The query; a pair whose value is <c>null</c> is left out, a repeated key keeps every value.</param>
    /// <returns>The step that makes it replace the current history entry.</returns>
    /// <exception cref="InvalidOperationException">Called with no session handling an event or mounting a page.</exception>
    public static GoTo To(string path, IEnumerable<KeyValuePair<string, string?>> query)
    {
        var navigator = Navigator.RequireCurrent();
        navigator.NavigateTo(path, query);
        return new GoTo(navigator);
    }

    /// <summary>
    ///     Leaves the app for <paramref name="path" />, a page of this site that the app does not render — one the
    ///     app's path base does not cover: <c>Go.Out("/tenants")</c> from an app mapped under <c>/new</c>.
    /// </summary>
    /// <remarks>
    ///     The address is used as written, with no path base in front of it, and the browser loads it as a page:
    ///     a <c>302</c> on the first request, a full-page navigation from a handler or a lifecycle hook. Only a
    ///     path on this site is taken — another site, a scheme, <c>//</c> and <c>/\</c> are refused — so pass what
    ///     the app wrote, never a value from the query string that <see cref="LocalUrl.Sanitize" /> has not seen.
    /// </remarks>
    /// <param name="path">A path on this site, starting with one <c>/</c>: <c>"/tenants"</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="path" /> could lead off this site.</exception>
    /// <exception cref="InvalidOperationException">Called with no session handling an event or mounting a page.</exception>
    public static void Out(string path) => Navigator.RequireCurrent().NavigateOut(path);

    /// <summary>Stays on this page with <paramref name="key" /> set in its query; a <c>null</c> value removes it.</summary>
    /// <remarks>
    ///     A move that changes only the query replaces the current history entry, so a
    ///     live search does not leave a Back stop at every pause; <c>.Pushing()</c> adds one instead.
    /// </remarks>
    /// <param name="key">The query parameter, matched without regard to case.</param>
    /// <param name="value">Its new value.</param>
    /// <returns>The step that makes it add a history entry: <c>Go.With("page", "2").Pushing()</c>.</returns>
    /// <exception cref="InvalidOperationException">Called with no session handling an event or mounting a page.</exception>
    public static GoTo With(string key, string? value)
    {
        var navigator = Navigator.RequireCurrent();
        navigator.SetQuery(key, value);
        return new GoTo(navigator);
    }

    /// <summary>
    ///     Stays on this page with <paramref name="key" /> set to a list, the key
    ///     repeated with brackets: <c>Go.With("drivers", ["ada", "theo"])</c> is <c>?drivers[]=ada&amp;drivers[]=theo</c>,
    ///     what a <c>[QueryParam] IReadOnlyList&lt;string&gt; Drivers</c> reads. A list with nothing to write removes
    ///     the key.
    /// </summary>
    /// <remarks>
    ///     Replaces the key in every form it had (<c>drivers</c>, <c>drivers[]</c>, <c>drivers[0]</c>), and the current
    ///     history entry; <c>.Pushing()</c> adds one instead.
    /// </remarks>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="key">The query parameter, matched without regard to case.</param>
    /// <param name="values">Its elements, in order; a null one, or one that writes as nothing, is left out.</param>
    /// <returns>The step that makes it add a history entry.</returns>
    /// <exception cref="InvalidOperationException">Called with no session handling an event or mounting a page.</exception>
    public static GoTo With<T>(string key, IEnumerable<T> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var navigator = Navigator.RequireCurrent();
        navigator.SetQueryList(key, QueryList.Texts(values));
        return new GoTo(navigator);
    }

    /// <summary>Stays on this page with each of <paramref name="values" /> set in its query, in one step.</summary>
    /// <remarks>Replaces the current history entry; <c>.Pushing()</c> adds one instead.</remarks>
    /// <param name="values">The parameters; one whose value is <c>null</c> is removed.</param>
    /// <returns>The step that makes it add a history entry.</returns>
    /// <exception cref="InvalidOperationException">Called with no session handling an event or mounting a page.</exception>
    public static GoTo With(params KeyValuePair<string, string?>[] values)
    {
        var navigator = Navigator.RequireCurrent();
        navigator.SetQuery(values);
        return new GoTo(navigator);
    }

    /// <summary>Stays on this page without <paramref name="key" /> in its query.</summary>
    /// <remarks>Replaces the current history entry; <c>.Pushing()</c> adds one instead.</remarks>
    /// <param name="key">The query parameter, matched without regard to case.</param>
    /// <returns>The step that makes it add a history entry.</returns>
    /// <exception cref="InvalidOperationException">Called with no session handling an event or mounting a page.</exception>
    public static GoTo Without(string key)
    {
        var navigator = Navigator.RequireCurrent();
        navigator.RemoveQuery(key);
        return new GoTo(navigator);
    }

    /// <summary>Stays on this page without any query.</summary>
    /// <remarks>Replaces the current history entry; <c>.Pushing()</c> adds one instead.</remarks>
    /// <returns>The step that makes it add a history entry.</returns>
    /// <exception cref="InvalidOperationException">Called with no session handling an event or mounting a page.</exception>
    public static GoTo Without()
    {
        var navigator = Navigator.RequireCurrent();
        navigator.ClearQuery();
        return new GoTo(navigator);
    }
}
