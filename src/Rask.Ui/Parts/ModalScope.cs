namespace Rask;

/// <summary>What the parts inside a dialog need of it: its id, for who closes it and what names it.</summary>
internal sealed record ModalScope(string Id)
{
    /// <summary>Whether it stands inside another one.</summary>
    /// <summary>Nobody has it before them yet, as far as the page knows: it stays shut until its trigger is pressed. So is what stands in it, however open.</summary>
    internal bool IsShut { get; init; }

    internal bool IsNested { get; init; }

    /// <summary>Whether the page behind it waits: the browser's own dialog, or else its popover.</summary>
    internal bool IsModal { get; init; } = true;

    /// <summary>Whether what is drawn here stands in a sheet, a dialog, a drawer or a popover that is shut.</summary>
    internal static bool InsideAShutOne => Here?.IsShut == true || PopupScope.Here?.IsShut == true;

    internal string TitleId => Id + "-title";

    internal string DescriptionId => Id + "-description";

    internal static ModalScope? Here => Context.Get<ModalScope>();

    internal (string, string?)[] Opens => IsModal ? [("command", "show-modal"), ("commandfor", Id), ("aria-haspopup", "dialog")]
        : [("popovertarget", Id), ("aria-haspopup", "dialog"), ("aria-expanded", "false")];

    internal (string, string?)[] Closes => IsModal ? [("command", "request-close"), ("commandfor", Id)] : [("popovertarget", Id), ("popovertargetaction", "hide")];
}
