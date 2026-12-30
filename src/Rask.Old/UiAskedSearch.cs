using System.Linq.Expressions;

namespace Rask.Old;

/// <summary>
///     A search a select or pillbox asks (<c>.Search(…)</c>, <c>.Choices(find, held:)</c>): the page hands it over in
///     every render, and one that is not the search the select last asked is asked again.
/// </summary>
internal static class UiAskedSearch
{
    /// <summary>
    ///     Whether <paramref name="one" /> and <paramref name="other" /> are the same search: the same method on the same
    ///     target, as delegates compare — a method group, or a lambda over nothing that changed. A lambda that closes over
    ///     a render's rows is another search in every render.
    /// </summary>
    internal static bool Same(Fn<string, Task<IEnumerable<Component?>>>? one, Fn<string, Task<IEnumerable<Component?>>>? other) =>
        EqualityComparer<Fn<string, Task<IEnumerable<Component?>>>?>.Default.Equals(one, other);

    /// <summary>What the log says of a select that was handed another search by every render its own answer made.</summary>
    /// <param name="page">The component that draws the select.</param>
    /// <param name="select">What the select is bound to, or its key; null for neither.</param>
    /// <param name="differs">What the search asked otherwise the last time; null when it cannot say.</param>
    internal static string AskedWithoutEnd(string page, string? select, string? differs) =>
        $"{page}'s select {(select is null ? "of a value" : "of " + select)} was handed another search by every render its own answer made"
        + $"{(differs is null ? string.Empty : $" ({differs} is another every time)")}, so it keeps the answer it has and asks again "
        + "once its reader or an event changes the page. Hand it a search that asks the same thing while nothing has changed: "
        + "keep a moment, a list or an object the filter reads in a field, instead of making it in Render.";

    /// <summary>The member a control is bound to, as the page wrote it: <c>row.DriverId</c>.</summary>
    /// <param name="bind">The control's <c>Bind</c>.</param>
    internal static string Written(LambdaExpression bind)
    {
        List<string> names = [];
        var at = bind.Body is UnaryExpression { NodeType: ExpressionType.Convert } cast ? cast.Operand : bind.Body;
        while (at is MemberExpression member)
        {
            // A closure keeps `this` in a field of the compiler's own.
            if (!member.Member.Name.StartsWith('<'))
            {
                names.Insert(0, member.Member.Name);
            }

            at = member.Expression;
        }

        return names.Count == 0 ? bind.Body.ToString() : string.Join('.', names);
    }

    /// <summary>Takes <paramref name="handed" /> as <paramref name="search" />, and tells <paramref name="owner" /> it changed when it is another search.</summary>
    internal static void Take(Component owner, ref Fn<string, Task<IEnumerable<Component?>>>? search, Fn<string, Task<IEnumerable<Component?>>>? handed)
    {
        if (!Same(search, handed))
        {
            BuilderRuntime.MarkChanged(owner);
        }

        search = handed;
    }
}
