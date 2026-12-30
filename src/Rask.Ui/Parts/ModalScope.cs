namespace Rask;

/// <summary>What the parts inside a dialog need of it: its id, for who closes it and what names it.</summary>
internal sealed record ModalScope(string Id)
{
    internal string TitleId => Id + "-title";

    internal string DescriptionId => Id + "-description";

    internal static ModalScope? Here => Context.Get<ModalScope>();

    internal (string, string?)[] Closes => [("command", "request-close"), ("commandfor", Id)];
}
