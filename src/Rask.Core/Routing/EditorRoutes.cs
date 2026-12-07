namespace Rask.Core.Routing;

/// <summary>
///     The two addresses an aggregate's editor (<c>Driver.Editor(…)</c>) opens at under the list page that draws it:
///     <c>/drivers/new</c> and <c>/drivers/{EditorId}/edit</c>. The routes generator registers them on that page, beside its
///     own templates, and <see cref="RouteUrl.New" /> and <see cref="RouteUrl.Edit{TId}" /> write them.
/// </summary>
internal static class EditorRoutes
{
    /// <summary>The segment that holds the id of the record being edited.</summary>
    internal const string Segment = "EditorId";

    /// <summary>The last segment of the address of a record not yet saved.</summary>
    internal const string New = "new";

    /// <summary>The last segment of the address of a stored record.</summary>
    internal const string Edit = "edit";

    /// <summary>How a registered template of a new record ends.</summary>
    internal const string NewSuffix = "/" + New;

    /// <summary>How a registered template of a stored record ends.</summary>
    internal const string EditSuffix = "/{" + Segment + "}/" + Edit;

    /// <summary>Whether the page has an editor's addresses registered: one of its templates names the editor's segment.</summary>
    internal static bool Has(Type page) => RouteRegistry.ParameterNamesOf(page).Contains(Segment);

    /// <summary>
    ///     What the address the reader stands at opens in an editor: whether it is the editor's (<c>/drivers/new</c>,
    ///     <c>/drivers/7/edit</c>), the list's path under it, the id's text (null for a new record), and the page the address
    ///     shows — null when the address resolves to no page.
    /// </summary>
    internal static EditorAddress Read(RouteState route)
    {
        var path = route.RoutePath;
        if (!RouteResolver.TryMatch(route.CurrentTable, path, out var chain, out var values, out var template) || chain.Count == 0)
        {
            return new EditorAddress(false, path, null, null);
        }

        var page = chain[^1];
        if (template.EndsWith(NewSuffix, StringComparison.Ordinal))
        {
            return new EditorAddress(true, Up(path, 1), null, page);
        }

        return template.EndsWith(EditSuffix, StringComparison.Ordinal) && values.TryGetValue(Segment, out var id) && id is not null
            ? new EditorAddress(true, Up(path, 2), id, page)
            : new EditorAddress(false, path, null, page);
    }

    // The path with its last `count` segments taken off: `/drivers/7/edit` → `/drivers`, `/new` → `/`.
    private static string Up(string path, int count)
    {
        var trimmed = path.TrimEnd('/');
        for (var i = 0; i < count; i++)
        {
            var at = trimmed.LastIndexOf('/');
            trimmed = at <= 0 ? "" : trimmed[..at];
        }

        return trimmed.Length == 0 ? "/" : trimmed;
    }
}

/// <summary>What an address opens in an editor (<see cref="EditorRoutes.Read" />).</summary>
/// <param name="Open">Whether the address is one of the editor's.</param>
/// <param name="List">The list's path: the address without the editor's part, as the routes match it.</param>
/// <param name="Editing">The id's text as the address gave it, or null for a new record.</param>
/// <param name="Page">The page the address shows, or null when it resolves to none.</param>
internal readonly record struct EditorAddress(bool Open, string List, string? Editing, Type? Page);
