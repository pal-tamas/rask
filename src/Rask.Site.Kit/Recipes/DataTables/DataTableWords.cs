namespace Rask.Site.Kit;

/// <summary>What the app's table says. An app in another language says it here.</summary>
internal static class DataTableWords
{
    public static string SelectAll => "Select all";
    public static string SelectRow => "Select row";
    public static string OpenMenu => "Open menu";
    public static string Unfold => "Show details";
    public static string View => "View";
    public static string Columns => "Toggle columns";
    public static string PageSize => "Rows per page";
    public static string FirstPage => "Go to first page";
    public static string PreviousPage => "Go to previous page";
    public static string NextPage => "Go to next page";
    public static string LastPage => "Go to last page";
    public static string NoRow => "No results.";
    public static string Yes => "Yes";
    public static string No => "No";

    public static string Page(int page, int pages) => $"Page {page} of {pages}";

    public static string Selected(int chosen, int total) => $"{chosen} of {total} row(s) selected.";

    public static string Shown(int from, int to, int total) => $"Showing {from} to {to} of {total} results";
}
