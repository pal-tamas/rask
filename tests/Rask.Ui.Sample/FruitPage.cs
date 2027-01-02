namespace Parcels;

/// <summary>A select the page listens to, with nothing chosen yet: every pick is sent and answered.</summary>
[Route("/picks/fruit")]
public sealed partial class FruitPage : Component
{
    private static readonly string[] Fruits = ["Apple", "Banana", "Blueberry", "Grapes", "Pineapple"];

    private string? _fruit;

    protected override Component? Render() =>
        Main.Class("grid max-w-sm gap-6 p-8")[
            Ui.Field[Ui.FieldLabel.For("fruit")["Fruit"], Ui.Select.Value(_fruit).OnChange(picked => _fruit = picked).Items(Fruits).Id("fruit")]];
}
