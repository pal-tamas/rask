namespace Rask;

/// <summary>What the parts inside a dialog need of it: its id, for who closes it and what names it.</summary>
internal sealed record ModalScope(string Id)
{
    /// <summary>Whether it stands inside another one.</summary>
    internal bool IsNested { get; init; }

    /// <summary>Whether the page behind it waits: the browser's own dialog, or else its popover.</summary>
    internal bool IsModal { get; init; } = true;

    internal string TitleId => Id + "-title";

    internal string DescriptionId => Id + "-description";

    internal static ModalScope? Here => Context.Get<ModalScope>();

    internal (string, string?)[] Opens => IsModal ? [("command", "show-modal"), ("commandfor", Id), ("aria-haspopup", "dialog")]
        : [("popovertarget", Id), ("aria-haspopup", "dialog"), ("aria-expanded", "false")];

    internal (string, string?)[] Closes => IsModal ? [("command", "request-close"), ("commandfor", Id)] : [("popovertarget", Id), ("popovertargetaction", "hide")];
}
