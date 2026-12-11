namespace Rask.Core.Routing;

/// <summary>What an address opens in an editor (<see cref="EditorRoutes.Read" />).</summary>
/// <param name="Open">Whether the address is one of the editor's.</param>
/// <param name="List">The list's path: the address without the editor's part, as the routes match it.</param>
/// <param name="Editing">The id's text as the address gave it, or null for a new record.</param>
/// <param name="Page">The page the address shows, or null when it resolves to none.</param>
internal readonly record struct EditorAddress(bool Open, string List, string? Editing, Type? Page);
