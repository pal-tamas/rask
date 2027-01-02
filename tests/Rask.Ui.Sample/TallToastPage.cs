namespace Parcels;

/// <summary>A message longer than the screen, raised over a page with a button in the corner the toasts stand in.</summary>
[Route("/tall-toast")]
public sealed partial class TallToastPage : Component
{
    private int _clicks;

    protected override Component? Render() => Main.Class("p-8")[
        Ui.Button.Id("raise").OnClick(() => Toast.Error(string.Concat(Enumerable.Repeat("It cannot be deleted, other records refer to it. ", 120))))["Delete"],
        Button.Id("corner").Class("fixed top-4 right-4").OnClick(() => _clicks++)["Corner"],
        Span.Id("clicks")[$"{_clicks}"]
    ];
}
