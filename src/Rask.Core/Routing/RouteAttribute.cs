namespace Rask.Core.Routing;

/// <summary>
///     Makes a component a page at the address you write, with no table of routes to keep. The build makes a method for every
///     page, so a link is code that compiles.
/// </summary>
/// <remarks>
///     <para>
///         The page is drawn where <c>Router</c> stands in the app. A segment in braces fills the property of its name, and the
///         property's type is the rule: <c>/users/abc</c> is not <c>/users/{Id}</c> when <c>Id</c> is a number, so the next page is
///         tried and then the not-found page.
///     </para>
///     <para><b>Links</b></para>
///     <list type="table">
///         <listheader><term>Write</term><description>To</description></listheader>
///         <item><term><c>NavLink.Href(Routes.UserPage(id))["Ada"]</c></term><description>link to a page</description></item>
///         <item><term><c>Routes.UserPage(id).Go()</c></term><description>go there from a handler</description></item>
///         <item><term><c>Go.With("page", "2")</c></term><description>stay here and change the query by its key; a page sets its own <c>[QueryParam]</c>, <c>Page = 2</c></description></item>
///         <item><term><c>Go.To("/legacy/users/42")</c></term><description>go to a path that is no page of the app</description></item>
///     </list>
///     <para>
///         Every move but a <c>[QueryParam]</c> set in a handler, <c>Go.With</c> and <c>Go.Without</c> adds a stop for the Back button; <c>.Replacing()</c> after it does
///         not.
///     </para>
///     <para><b>The query</b></para>
///     <para>
///         A property marked <c>[QueryParam]</c> is read from the query under its name in camelCase. A key that is missing, or that
///         its type cannot read, leaves the value the property was declared with. It is written the same way: <c>Page = 2</c> in a
///         handler, or a control bound to it, moves the address in place, and a list goes back to its first page when what it is
///         read under changes. Keep what a reader would share or come back to in
///         the query: a filter, a sort, a page number.
///     </para>
///     <para><b>A page inside a page</b></para>
///     <para>
///         <c>[ParentRoute(typeof(Layout))]</c> puts a page where its layout says <c>Outlet</c>, under the layout's address; an empty
///         template is the layout's first page. <c>[Over&lt;UsersPage&gt;]</c> draws a page over another one, as a dialog over its
///         list.
///     </para>
///     <para><b>More than one address</b></para>
///     <para>
///         Write <c>[Route]</c> again for each. <c>Routes</c> links to the first, so an old address goes on working below the new one.
///     </para>
///     <code source="RoutingNestedLayout.cs">A layout with its pages inside: https://rask.sh/docs/guides/routing/</code>
///     <para><b>A list in the query</b></para>
///     <para>
///         <c>[QueryParam] public IReadOnlyList&lt;string&gt; Drivers</c> is the key repeated with brackets,
///         <c>?drivers[]=ada&amp;drivers[]=theo</c>. <c>Go.With("drivers", list)</c> writes it. An element that cannot be read is left out.
///     </para>
///     <para><b>What the page is called</b></para>
///     <para>
///         <c>PageTitle</c> is what the page says it is. The layout shows it: <c>route.Title</c> of the <c>RouteState</c> it takes in its
///         constructor, in a breadcrumb or in <c>HeadAssets => Title[route.Title]</c>. When the title is a record's name, the page itself
///         loads the record, and the layout follows when it is there.
///     </para>
///     <para><b>Nothing there</b></para>
///     <para>
///         An address of no page shows a not-found page inside the app's layout, with the status 404, and so does a page whose
///         <c>Product.Find(Id)</c> finds nothing. For a page of your own mark one component <c>[NotFound]</c>.
///     </para>
///     <para>
///         Going somewhere in code, redirects and the Back button: <see href="https://rask.sh/docs/guides/navigation/">moving the reader</see>.
///     </para>
///     <code source="RoutingNavigator.cs">Buttons that change this page's query: https://rask.sh/docs/guides/routing/</code>
///     <code source="RoutingRouteState.cs">The address as it changes: https://rask.sh/docs/guides/routing/</code>
///     <para><b>The common mistake</b></para>
///     <para>
///         <c>A.Href("/users/1")</c> for a page of the app: it works, and it loads the whole app again. <c>NavLink</c> changes the
///         page in place. The same goes for a <c>Target</c> on a <c>NavLink</c>. Keep <c>A</c> for addresses outside the app.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// [Route("/users/{Id}")]
/// public sealed partial class UserPage : Component
/// {
///     public int Id { get; set; }
///
///     [QueryParam] public string Tab { get; set; } = "profile";
///
///     protected override string? PageTitle => $"User {Id}";
///
///     protected override Component? Render() =>
///         Div[
///             H1[$"User {Id}, {Tab}"],
///             NavLink.Href(Routes.UserPage(Id + 1))["Next"],
///             Button.OnClick(() => Routes.UserPage(Id, Tab: "orders").Go())["Orders"]
///         ];
/// }
///     ]]></code>
///     <para>A layout and the page it opens with:</para>
///     <code><![CDATA[
/// [Route("/team")]
/// public sealed partial class TeamLayout : Component
/// {
///     protected override Component? Render() => Div[Nav[NavLink.Href(Routes.TeamHome())["Team"]], Main[Outlet]];
/// }
///
/// [Route(""), ParentRoute(typeof(TeamLayout))]
/// public sealed partial class TeamHome : Component
/// {
///     protected override Component? Render() => H1["Team"];
/// }
///     ]]></code>
/// </example>
/// <param name="template">The address, such as <c>/users/{Id}</c>; <c>{Id?}</c> may be left out.</param>
/// <page address="routing" title="Routing" group="Frontend" order="5" search="Routing in C#: pages, typed links and parameters" />
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class RouteAttribute(string template) : Attribute
{
    /// <summary>The URL template this page is registered under.</summary>
    public string Template { get; } = template;
}
