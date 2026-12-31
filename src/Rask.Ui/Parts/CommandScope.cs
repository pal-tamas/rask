namespace Rask;

/// <summary>What the parts of a command share: the id its list is known by.</summary>
internal sealed record CommandScope(string Id)
{
    internal static CommandScope? Here => Context.Get<CommandScope>();

    internal string ListId => Id + "-list";
}
