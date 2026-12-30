namespace TodoApp;

/// <summary>(b) The way of one click, told as you scroll.</summary>
[Route("/b")]
public sealed partial class OneClickPage : Component
{
    private static readonly (string Act, string Heading, string Says, string File, string Key)[] Steps =
    [
        ("type", "You type.", "The field holds it. Label, input and message are one line.", "page", "field"),
        ("leave", "Too long.", "The title knows its own rule, and the field says it. No page repeats it.", "todo", "rule"),
        ("fix", "You press Add.", "The form has no errors, so it asks for a new todo.", "page", "save"),
        ("add", "It is saved.", "One method of the todo. No SQL, no service, nothing to register.", "todo", "create"),
        ("read", "The list reads itself again.", "It heard that a todo was saved. Nobody had to tell it.", "page", "read"),
        ("draw", "One row is drawn.", "The rest of the page is left alone.", "page", "list"),
    ];

    protected override string? PageTitle => "Rask: the way of one click";

    protected override Component? Render() =>
        Div.Class("home b").Data(("show", "b"))[
            Bar,
            Main[
                Div.Class("story")[
                Div.Class("intro")[
                    H1["What one", Br, "click does."],
                    P["Rask is a web framework for C#. This is a whole todo app, and it is running. Scroll, or touch it."]],
                    Div.Class("stage")[Div.Class("stage-in")[Running]],
                    Ol.Class("steps")[
                        Steps.Select((s, at) => Li.Key(at).Class("step").Data(("act", s.Act))[
                            H2[s.Heading],
                            P[s.Says],
                            Piece(s.File, s.Key)])]],
                Section.Class("sec whole")[
                    H2["That was all of it."],
                    Div.Class("files")[
                        Div[P.Class("name")["Todo.cs"], CodeLines.File(SourceFile.Aggregate)],
                        Div[P.Class("name")["TodosPage.cs"], CodeLines.File(SourceFile.Page)]]],
                Below]];

    private static Component Piece(string file, string key)
    {
        var from = file == "page" ? SourceFile.Page : SourceFile.Aggregate;
        var lines = from.Lines.Where(l => l.Lesson?.Key == key).ToList();
        return Div.Class("piece")[P.Class("name")[from.Name], CodeLines.File(from).From(lines[0].Number).To(lines[^1].Number).Dedent(true)];
    }
}
