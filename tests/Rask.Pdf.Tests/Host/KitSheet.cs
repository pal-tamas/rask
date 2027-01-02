namespace Rask.Pdf.Tests.Host;

/// <summary>The stylesheet of an app that imports the kit: the sample's (tests/Rask.Ui.Sample), which this project's build compiles.</summary>
internal static class KitSheet
{
    internal static string Css { get; } = File.ReadAllText(Path.Combine(SiteDemoPdfTests.Repo(), "tests", "Rask.Ui.Sample", "wwwroot", "css", "app.css"));
}
