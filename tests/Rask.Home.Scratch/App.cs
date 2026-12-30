using Todos;

namespace TodoApp;

public sealed partial class App : Component
{
    protected override Component? HeadAssets => [Title["Rask"], Link.Rel("stylesheet").Href("/home.css"), Script.Src("/home.js").Defer(true), Meta.Name("viewport").Content("width=device-width, initial-scale=1")];

    protected override Component? Render() => [Router];
}

[Route("/two")]
public sealed partial class TwoPage : Component
{
    protected override Component? Render() => [TodosPage, Hr, TodosPage];
}
