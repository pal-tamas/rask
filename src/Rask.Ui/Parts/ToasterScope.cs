namespace Rask;

/// <summary>What the parts of a <c>Toaster</c> need of it.</summary>
internal sealed record ToasterScope(int Limit)
{
    internal static ToasterScope? Here => Context.Get<ToasterScope>();
}
