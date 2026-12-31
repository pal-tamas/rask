namespace Rask;

public static partial class Ui
{
    /// <summary>What a chart's series are called and drawn in, by the name of the member each reads: shadcn's <c>ChartConfig</c>.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// Ui.ChartConfig config = new()
    /// {
    ///     ["desktop"] = new() { Label = "Desktop", Color = "var(--chart-1)" },
    ///     ["mobile"] = new() { Label = "Mobile", Color = "var(--chart-2)" },
    /// };
    ///     ]]></code>
    /// </example>
    public sealed class ChartConfig() : Dictionary<string, ChartConfigItem>(StringComparer.Ordinal);

    /// <summary>What one series is called and drawn in.</summary>
    public sealed record ChartConfigItem
    {
#pragma warning disable S3218 // shadcn's name for it, beside Ui.Label, which is a part
        /// <summary>What the tooltip and the legend call it.</summary>
        public string? Label { get; init; }
#pragma warning restore S3218

        /// <summary>The icon that stands for it, in place of a square of its colour.</summary>
        public LucideIcon? Icon { get => field?.Again(); init; }

        /// <summary>Its colour, which the chart in it reads as <c>var(--color-desktop)</c>.</summary>
        public string? Color { get; init; }

        /// <summary>Its colour, where the dark has another.</summary>
        public ChartTheme? Theme { get; init; }
    }

    /// <summary>A colour for the light and one for the dark.</summary>
    /// <param name="Light">In the light.</param>
    /// <param name="Dark">In the dark.</param>
    public sealed record ChartTheme(string Light, string Dark);
}
