namespace Rask;

/// <summary>shadcn's <c>ResizableHandle</c>: the line between two panels, which the reader moves. The arrow keys move it while it has the focus. <c>.Aria("label", …)</c> says what it parts.</summary>
public sealed partial class UiResizableHandle : UiBlock
{
    // The line of panels beside each other stands upright.
    private static HTMLDivElement Separator(HTMLDivElement line)
    {
        var lies = ResizableScope.Here?.IsVertical == true;
        return line.TabIndex(0).Style($"touch-action:none;flex-basis:auto;cursor:{(lies ? "ns-resize" : "ew-resize")}").Data("rask-resize", "")
            .Aria("orientation", lies ? "horizontal" : "vertical");
    }
}
