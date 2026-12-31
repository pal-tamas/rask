namespace Parcels;

/// <summary>Picks whose answers wait: what a list says between the press and the answer (scripts/shadcn/pictures.cs). A carrot is refused.</summary>
[Route("/picks")]
public sealed partial class PicksPage : Component
{
    private static readonly string[] Dishes = ["Apple", "Banana", "Carrot"];

    private string _dessert = "Apple";
    private string _starter = "Apple";
    private string[] _basket = ["Apple"];

    protected override Component? Render() =>
        Main.Class("grid max-w-sm gap-6 p-8")[
            Ui.Field[Ui.FieldLabel.For("dessert")["Dessert"], Ui.Select.Value(_dessert).OnChange(Dessert).Items(Dishes).Id("dessert")],
            Ui.Field[Ui.FieldLabel.For("starter")["Starter"], Ui.Combobox.Value(_starter).OnChange(Starter).Items(Dishes).Id("starter")],
            Ui.Field[Ui.FieldLabel.For("basket")["Basket"], Ui.Combobox.Value(_basket).OnChange(Basket).Items(Dishes).Id("basket")]];

    private async Task Dessert(string picked)
    {
        await PickAnswers.Next;
        _dessert = picked == "Carrot" ? _dessert : picked;
    }

    private async Task Starter(string picked)
    {
        await PickAnswers.Next;
        _starter = picked == "Carrot" ? _starter : picked;
    }

    private async Task Basket(string[] picked)
    {
        await PickAnswers.Next;
        _basket = picked.Contains("Carrot") ? _basket : picked;
    }
}

/// <summary>Whether the picks are answered.</summary>
internal static class PickAnswers
{
    private static TaskCompletionSource? _gate;

    internal static Task Next => _gate?.Task ?? Task.CompletedTask;

    internal static bool AreHeld => _gate is not null;

    internal static void Hold() => _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    internal static void Go() => Interlocked.Exchange(ref _gate, null)?.SetResult();
}

[Route("/picks/answers")]
public sealed partial class PickAnswersPage : Component
{
    protected override Component? Render() =>
        Main.Class("flex gap-2 p-8")[
            Ui.Button.OnClick(PickAnswers.Hold)["Hold"],
            Ui.Button.OnClick(PickAnswers.Go)["Answer"],
            Output[PickAnswers.AreHeld ? "held" : "free"]];
}
