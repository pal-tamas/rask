namespace Rask;

/// <summary>shadcn's <c>MenubarContent</c>: the menu under its word.</summary>
public sealed partial class UiMenubarContent : UiMenuContent
{
    // The other words of the bar are one move away.
    private protected override bool Locks => false;
}
