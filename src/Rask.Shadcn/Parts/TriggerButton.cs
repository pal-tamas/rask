namespace Rask.Shadcn;

/// <summary>The button of a part that opens or closes something: the one written inside, or an outlined one around its words.</summary>
internal static class TriggerButton
{
    internal static UiButton Of(IEnumerable<Component?>? written)
    {
        Component?[] children = [.. written ?? []];
        return children switch
        {
            [UiButton own] => own,
            [UiInputGroupButton own] => own.Plain(),
            _ => (UiButton)Ui.Button.Outline[children],
        };
    }
}
