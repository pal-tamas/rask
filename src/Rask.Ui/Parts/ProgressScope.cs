namespace Rask;

/// <summary>What a progress tells the value written in it.</summary>
internal sealed record ProgressScope(double? Share, string LabelId)
{
    internal string? Words => Share?.ToString("P0", CultureInfo.CurrentCulture);

    internal string? Width => Share is { } share ? string.Create(CultureInfo.InvariantCulture, $"width:{share * 100:0.##}%") : null;

    internal static ProgressScope? Here => Context.Get<ProgressScope>();
}
