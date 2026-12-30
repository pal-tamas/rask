namespace Rask.Shadcn;

/// <summary>What a menu's group of radio rows tells them: which is chosen, and how to choose.</summary>
internal sealed record MenuRadioScope(string? Chosen, Func<string, Task> Choose)
{
    internal static MenuRadioScope? Here => Context.Get<MenuRadioScope>();
}
