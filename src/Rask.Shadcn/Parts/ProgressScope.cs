namespace Rask.Shadcn;

/// <summary>What a progress tells the value written in it.</summary>
internal sealed record ProgressScope(double? Share, string LabelId)
{
    internal string? Words => Share?.ToString("P0", CultureInfo.CurrentCulture);

    internal static ProgressScope? Here => Context.Get<ProgressScope>();
}
