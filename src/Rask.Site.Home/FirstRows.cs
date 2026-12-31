namespace Rask.Site.Home;

/// <summary>
///     The database every visit begins with: the two todos, made once and kept as a file of the app (home.db), so nothing is created or saved before the
///     first press. ReadyDatabaseTests holds it to the model, and writes it anew with <c>RASK_UPDATE_GOLDEN=1</c>.
/// </summary>
internal static class FirstRows
{
    internal const string Resource = "home.db";

    internal static void WriteTo(string file)
    {
        using var from = typeof(FirstRows).Assembly.GetManifestResourceStream(Resource)!;
        using var to = File.Create(file);
        from.CopyTo(to);
    }
}
