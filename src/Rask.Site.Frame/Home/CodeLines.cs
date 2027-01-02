namespace Rask.Site.Frame;

/// <summary>A file to read. A statement that does something in the app is a link to itself: pressed, it lights and says what.</summary>
internal sealed partial class CodeLines : Component
{
    public required SourceFile File { get; set; }

    protected override Component? Render() =>
        Div.Class("code").Data("slot", "code")[
            Div.Class("beam").Aria("hidden", "true"),
            Pieces().Select(piece =>
                piece[0].Lesson is { } lesson
                    ? A.Key(piece[0].Number).Id(lesson.Id).Href("#" + lesson.Id).Class("ln").Data(("k", lesson.Key), ("says", lesson.Says))[
                        piece.Select(Line), Span.Class("tell")[lesson.Says]]
                    : Div.Key(piece[0].Number).Class("ln")[piece.Select(Line)])];

    // The lines of one statement are one thing to press.
    private List<List<SourceLine>> Pieces()
    {
        var pieces = new List<List<SourceLine>>();
        foreach (var line in File.Lines)
        {
            if (pieces.Count > 0 && ReferenceEquals(pieces[^1][0].Lesson, line.Lesson))
            {
                pieces[^1].Add(line);
            }
            else
            {
                pieces.Add([line]);
            }
        }

        return pieces;
    }

    private static Component Line(SourceLine line) =>
        Span.Key(line.Number).Class("code-row")[
            line.Words.Select(static word => Word(word.Kind, word.Text)), "\n"];

    private static Component Word(char kind, string text) => kind == '_' ? text : Span.Class(kind.ToString())[text];
}
