namespace TodoApp;

/// <summary>(a) One object: the app and its code in one frame, moving together.</summary>
[Route("/a")]
public sealed partial class OneObjectPage : Component
{
    protected override string? PageTitle => "Rask: the whole app is two files";

    protected override Component? Render() =>
        Div.Class("home a").Data(("show", "a"))[
            Bar,
            Main[
                Div.Class("intro")[
                    H1["Touch the app. ", Br, "Watch the code."],
                    P["Rask is a web framework for C#. This todo app is two files, and it is running here."]],
                Section.Class("object")[
                    Div.Class("stage")[Running],
                    Div.Class("tabs").Role("tablist")[
                        Button.Type(ButtonType.Button).Role("tab").Data(("file", "page")).Aria("selected", "true")["TodosPage.cs"],
                        Button.Type(ButtonType.Button).Role("tab").Data(("file", "todo")).Aria("selected", "false")["Todo.cs"]],
                    Div.Class("pane pane-page").Data(("pane", "page"), ("on", ""))[CodeLines.File(SourceFile.Page)],
                    Div.Class("pane pane-todo").Data(("pane", "todo"))[CodeLines.File(SourceFile.Aggregate)],
                    P.Class("caption").Data(("caption", "")).Aria("live", "polite")["Press a line to see what it does."]],
                Below]];
}
