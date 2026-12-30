namespace Rask.Shadcn;

public sealed partial class UiBadge
{
    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria) => UiDrawing.Space(Children);
}
