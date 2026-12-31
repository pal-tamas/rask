namespace Rask;

/// <summary>What a panel and a handle need of their group: which way it lies, and the size of a panel that says none.</summary>
internal sealed record ResizableScope(bool IsVertical, double Share)
{
    internal static ResizableScope? Here => Context.Get<ResizableScope>();
}
