namespace Rask;

/// <summary>shadcn's <c>CommandDialog</c>: a <c>Command</c> in a dialog. A trigger inside opens it, or the page does, by <see cref="Open" />.</summary>
public sealed partial class UiCommandDialog : Component
{
    /// <inheritdoc cref="UiModal.Open" />
    public bool? Open { get; set; }

    /// <inheritdoc cref="UiModal.OnClose" />
    public Callback OnClose { get; set; }

    /// <summary>Its name for a screen reader; nothing is drawn.</summary>
    public string? Title { get; set; }

    /// <summary>What it is for, for a screen reader.</summary>
    public string? Description { get; set; }

    /// <summary>Classes for the window.</summary>
    public string? Class { get; set; }

    /// <summary>Whether it has a cross. It has none.</summary>
    public bool? ShowCloseButton { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        Component?[] children = [.. Children ?? []];
        var trigger = children.OfType<UiDialogTrigger>().FirstOrDefault();
        return Ui.Dialog.Open(Open).OnClose(OnClose)[
            trigger,
            Ui.DialogContent.ShowCloseButton(ShowCloseButton == true).Class(UiLook.CommandDialog + " " + Class)[
                Ui.DialogHeader.Class("ui-unseen")[
                    Ui.DialogTitle[Title ?? RaskStrings.Get(RaskString.SelectSearchPlaceholder, "Search...")],
                    Description is { } about ? Ui.DialogDescription[about] : null
                ],
                Markup.Fragment[children.Where(child => !ReferenceEquals(child, trigger))]
            ]
        ];
    }
}
