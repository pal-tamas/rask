using System.Globalization;

namespace Parcels;

/// <summary>What the app's table says, in the reader's language.</summary>
internal static class DataTableWords
{
    public static string SelectAll => Say("Select all", "Összes kijelölése");
    public static string SelectRow => Say("Select row", "Sor kijelölése");
    public static string OpenMenu => Say("Open menu", "Menü megnyitása");
    public static string Unfold => Say("Show details", "Részletek");
    public static string View => Say("View", "Nézet");
    public static string Columns => Say("Toggle columns", "Oszlopok");
    public static string PageSize => Say("Rows per page", "Sorok oldalanként");
    public static string FirstPage => Say("Go to first page", "Ugrás az első oldalra");
    public static string PreviousPage => Say("Go to previous page", "Ugrás az előző oldalra");
    public static string NextPage => Say("Go to next page", "Ugrás a következő oldalra");
    public static string LastPage => Say("Go to last page", "Ugrás az utolsó oldalra");
    public static string NoRow => Say("No results.", "Nincs találat.");
    public static string Yes => Say("Yes", "Igen");
    public static string No => Say("No", "Nem");

    public static string Page(int page, int pages) => Say($"Page {page} of {pages}", $"{page}. oldal, összesen {pages}");

    public static string Selected(int chosen, int total) => Say($"{chosen} of {total} row(s) selected.", $"{total} sorból {chosen} kijelölve.");

    public static string Shown(int from, int to, int total) => Say($"Showing {from} to {to} of {total} results", $"{total} találatból {from}–{to}.");

    private static string Say(string english, string hungarian) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "hu" ? hungarian : english;
}
