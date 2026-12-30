namespace TodoApp;

/// <summary>Lines of a file. One that does something in the app can be pressed, and says what.</summary>
internal sealed partial class CodeLines : Component
{
    public required SourceFile File { get; set; }

    /// <summary>First line, from 1.</summary>
    public int? From { get; set; }

    /// <summary>Last line.</summary>
    public int? To { get; set; }

    /// <summary>Without the margin all of them share.</summary>
    public bool? Dedent { get; set; }

    protected override Component? Render()
    {
        var shown = File.Lines.Where(l => l.Number >= (From ?? 1) && l.Number <= (To ?? int.MaxValue)).ToList();
        // A piece on its own stands at the margin: what all its lines are set in by is left off.
        var cut = Dedent == true ? shown.Where(l => l.Words.Count > 0).Min(l => l.Words[0].Text.Trim().Length == 0 ? l.Words[0].Text.Length : 0) : 0;
        return Div.Class("code")[
            shown.Select(line =>
                line.Lesson is { } lesson
                    ? Button.Key(line.Number).Type(ButtonType.Button).Class("ln").Data(("k", lesson.Key), ("says", lesson.Says))[Text(line, cut)]
                    : (Component)Div.Key(line.Number).Class("ln")[Text(line, cut)])];
    }

    private Component Text(SourceLine line, int cut) =>
        Span[line.Words.Count == 0 ? "​" : null, line.Words.Select((w, at) => at == 0 && cut > 0 ? (w.Kind, Text: w.Text[cut..]) : w).Select((w, at) => string.Equals(w.Kind, "pun", StringComparison.Ordinal) ? (Component)Span.Key(at)[w.Text] : Span.Key(at).Class(w.Kind)[w.Text])];
}
