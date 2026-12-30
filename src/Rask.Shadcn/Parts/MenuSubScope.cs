namespace Rask.Shadcn;

/// <summary>The name a menu beside a row hangs from.</summary>
internal sealed record MenuSubScope(string Anchor)
{
    internal static MenuSubScope? Here => Context.Get<MenuSubScope>();
}
