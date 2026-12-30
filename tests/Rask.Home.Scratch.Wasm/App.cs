namespace TodoApp;

public sealed partial class App : Component
{
    protected override Component? HeadAssets =>
    [
        Title["Rask"], Meta.Charset("utf-8"), Meta.Name("viewport").Content("width=device-width, initial-scale=1, viewport-fit=cover"),
        Link.Rel("stylesheet").Href("/css/app.css"), Link.Rel("stylesheet").Href("/home.css"), Script.Src("/home.js").Defer(true)
    ];

    protected override Component? Render() => [Router];
}

/// <summary>The door to the three.</summary>
[Route("/")]
public sealed partial class DoorPage : Component
{
    protected override Component? Render() =>
        Main.Class("grid max-w-md gap-3 p-6")[
            Ui.Button.Outline.Href(Routes.OneObjectPage())["(a) One object"],
            Ui.Button.Outline.Href(Routes.OneClickPage())["(b) The way of one click"],
            Ui.Button.Outline.Href(Routes.WovenPage())["(c) Woven"]];
}
