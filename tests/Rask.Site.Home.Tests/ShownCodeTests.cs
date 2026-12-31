namespace Rask.Site.Home;

/// <summary>What the home page promises of the code it shows.</summary>
public sealed class ShownCodeTests
{
    public static TheoryData<string> Files => ["Todo.cs", "TodosPage.cs"];

    private static SourceFile File(string name) => string.Equals(name, "Todo.cs", StringComparison.Ordinal) ? SourceFile.Aggregate : SourceFile.Page;

    private static string Text(SourceLine line) => string.Concat(line.Words.Select(w => w.Text));

    [Theory]
    [MemberData(nameof(Files))]
    public void No_line_is_wider_than_a_phone(string name)
    {
        var lines = File(name).Lines.Select(Text);

        var wide = lines.Where(line => line.Length > 44).ToList();

        Assert.Empty(wide);
    }

    /// <summary>A lesson is found by how its statement begins, so an edit of the file can lose one without a word.</summary>
    [Theory]
    [MemberData(nameof(Files))]
    public void Every_lesson_stands_at_one_place_and_has_all_its_lines(string name)
    {
        var file = File(name);

        var astray = file.Lessons.Where(lesson =>
        {
            var at = file.Lines.Where(line => ReferenceEquals(line.Lesson, lesson)).Select(line => line.Number).ToList();
            return at.Count != lesson.Lines || at[^1] - at[0] != lesson.Lines - 1;
        }).Select(lesson => lesson.Key).ToList();

        Assert.Empty(astray);
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void The_text_on_the_page_is_the_file(string name)
    {
        using var reader = new StreamReader(typeof(SourceFile).Assembly.GetManifestResourceStream("raksrc/" + name)!);

        var shown = string.Join('\n', File(name).Lines.Select(Text));

        Assert.Equal(reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd(), shown);
    }
}
