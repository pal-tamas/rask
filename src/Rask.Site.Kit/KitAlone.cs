namespace Rask.Site.Kit;

/// <summary>An example that has the window to itself.</summary>
public sealed partial class KitAlone : Component
{
    public required string Name { get; set; }

    protected override Component? Render() => Div.Class("min-h-svh bg-background text-foreground")[KitExampleOf.Name(Name), Ui.Toaster];
}
