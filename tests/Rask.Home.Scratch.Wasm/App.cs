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
