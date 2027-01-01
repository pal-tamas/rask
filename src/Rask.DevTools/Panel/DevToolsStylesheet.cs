namespace Rask.DevTools.Panel;

/// <summary>The panel's own sheet: shadcn's look for the parts it draws with, and the classes its pages write.</summary>
internal static class DevToolsStylesheet
{
    private const string Resource = "Rask.DevTools.panel.css";

    /// <summary>The compiled CSS, read once.</summary>
    internal static string Css { get; } = Read();

    private static string Read()
    {
        using var stream = typeof(DevToolsStylesheet).Assembly.GetManifestResourceStream(Resource)
                           ?? throw new InvalidOperationException(
                               $"Rask.DevTools is missing its embedded '{Resource}'. This is a packaging fault in Rask.DevTools.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
