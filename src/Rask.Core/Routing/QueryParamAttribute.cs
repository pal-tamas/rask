namespace Rask.Core.Routing;

/// <summary>
///     Keeps this property in the page's address, under its name in camelCase: <c>[QueryParam] public SortDirection Dir { get; set; }</c>
///     reads <c>?dir=descending</c>, and <c>Dir = SortDirection.Ascending</c> in a handler moves the address.
/// </summary>
/// <remarks>
///     <para>
///     The property is the address. A handler sets it, or a control is bound to it, and the address follows in place of the
///     current history entry; everything one handler sets moves at once. A link, <c>Routes.X(…)</c>, adds a stop for the Back
///     button instead. A property that holds what the page was built with is left out of the address, and so is an empty text;
///     blanks around a text are cut.
///     </para>
///     <para>
///     A control bound to it speaks as it is used, with no <c>.Live()</c>. In a form that does something with a submit, the
///     submit moves the address, with every property its fields wrote. When a property a query reads moves, the one the query
///     hands to <c>Paginate</c> or <c>Skip</c> goes back to the first page, unless the same handler sets it.
///     </para>
///     <para>
///     Only a property that says so is filled from the address: a page's other public properties (a form's
///     <c>Password</c>) are never settable from a link. Give <paramref name="name" /> only when the key differs from
///     the camelCase name — RASK242 reports one that repeats it. A value the property cannot hold (an unknown enum
///     word from an old bookmark, <c>?page=abc</c>) is read as if the key were not there: the property keeps its
///     initializer.
///     </para>
///     <para>
///     The common mistake is to use such a property as a place to work in: each value it is given is in the address. Keep a
///     value the reader would not share in a plain property.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// [Route("/pears")]
/// public sealed partial class PearsPage : Component
/// {
///     private static readonly string[] Pears = ["Anjou", "Bartlett", "Bosc", "Comice", "Concorde"];
///
///     [QueryParam] public string? Search { get; set; }
///
///     [QueryParam] public int Page { get; set; } = 1;
///
///     private Query<List<string>> Found => Query(() =>
///         Pears.Where(p => p.Contains(Search ?? "", StringComparison.OrdinalIgnoreCase)).Skip((Page - 1) * 2).Take(2).ToList());
///
///     protected override Component? Render() => Div[
///         Input.Bind(() => Search).AriaLabel("Search"),
///         Ul[(Found.Data ?? []).Select(p => Li.Key(p)[p])],
///         Button.OnClick(() => Page++)["Next"]
///     ];
/// }
///     ]]></code>
/// </example>
/// <param name="name">The query key, when it is not the property's name in camelCase.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class QueryParamAttribute(string? name = null) : Attribute
{
    /// <summary>The query key, or <see langword="null" /> for the property's name in camelCase.</summary>
    public string? Name { get; } = name;
}
