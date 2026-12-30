namespace Rask.Shadcn;

/// <summary>What a radio group tells its items: the name they share, what is chosen, and how to choose.</summary>
internal sealed record RadioScope(string Name, object? Chosen, bool Disabled, bool Invalid, Func<object?, Task>? Choose)
{
    internal static RadioScope? Here => Context.Get<RadioScope>();
}
