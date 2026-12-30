namespace TodoApp;

/// <summary>(c) Woven: the page's file, and under each line the piece of the app it makes.</summary>
[Route("/c")]
public sealed partial class WovenPage : Component
{
    protected override string? PageTitle => "Rask: an app between its own lines";

    protected override Component? Render()
    {
        var file = SourceFile.Page;
        int End(string key) => file.Lines.Last(l => l.Lesson?.Key == key).Number;
        int[] cuts = [0, End("field"), End("submit"), End("list"), End("left"), file.Lines.Count];
        return Div.Class("home c").Data(("show", "c"))[
            Bar,
            Main[
                Div.Class("loom")[
                Div.Class("intro")[
                    H1["This is the", Br, "whole app."],
                    P["Rask is a web framework for C#. This is a todo app in two files, and each piece of it runs under the line that made it."]],
                    Section.Class("sheet woven").Data(("woven", ""))[
                        Div.Class("sheet-bar")[
                            Span.Class("name")["TodosPage.cs"],
                            Ui.Label[ "Code", Ui.Switch.Checked(true).Class("fold")]],
                        Enumerable.Range(0, cuts.Length - 1).Select(n =>
                            Div.Key(n).Class("seg").Style($"order:{(n * 2) + 1}")[Div[CodeLines.File(file).From(cuts[n] + 1).To(cuts[n + 1])]]),
                        Running],
                    Section.Class("sheet other")[
                        Div.Class("sheet-bar")[Span.Class("name")["Todo.cs"]],
                        CodeLines.File(SourceFile.Aggregate)],
                    Section.Class("again")[
                        H2["Open it twice."],
                        P["What one saves, the other shows. No line for that."],
                        Div.Class("twin")[Running]]],
                Div.Class("strip").Aria("live", "polite"),
                Below]];
    }
}
