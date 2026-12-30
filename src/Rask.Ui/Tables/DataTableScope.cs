namespace Rask;

/// <summary>What the parts around a data table need of it: its columns that can be hidden, its page, its rows chosen.</summary>
internal sealed record DataTableScope(
    IReadOnlyList<(string Key, string Name, bool Shown)> Columns, Func<string, bool, Task> Show, int Page, int Pages, int Size, int Total, int? Chosen,
    Func<int, RouteUrl>? Address, Func<int, Task> Go, Func<int, Task>? Resize)
{
    internal static DataTableScope? Here => Context.Get<DataTableScope>();
}
