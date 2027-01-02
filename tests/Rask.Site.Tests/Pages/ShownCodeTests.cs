using Rask.Site.Frame;
using Rask.Site.Kit;

namespace Rask.Site.Tests.Pages;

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

    /// <summary>A step links to its line by the line's key: one that names none would lead nowhere.</summary>
    [Fact]
    public void Every_step_of_what_happens_leads_to_a_line()
    {
        var lines = SourceFile.Page.Lessons.Concat(SourceFile.Aggregate.Lessons).Select(lesson => lesson.Key).ToHashSet(StringComparer.Ordinal);

        var astray = Flow.All.SelectMany(flow => flow.Steps).Where(step => !lines.Contains(step.Key)).ToList();

        Assert.Empty(astray);
        Assert.Equal("Todo.cs", Flow.All[0].Steps[2].File);
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void The_text_on_the_page_is_the_file(string name)
    {
        using var reader = new StreamReader(typeof(SourceFile).Assembly.GetManifestResourceStream("raksrc/" + name)!);

        var shown = string.Join('\n', File(name).Lines.Select(Text));

        Assert.Equal(reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd(), shown);
    }

    /// <summary>Made with the docs' colours by scripts/docs.cs, from the file as it is now.</summary>
    [Theory]
    [MemberData(nameof(Files))]
    public void Its_colours_are_made_from_it(string name)
    {
        using var reader = new StreamReader(typeof(SourceFile).Assembly.GetManifestResourceStream("home/colours.txt")!);
        var made = reader.ReadToEnd().Split('\n').Select(static line => line.Split(' ')).Single(line => string.Equals(line[0], name, StringComparison.Ordinal))[1];

        Assert.Equal(CodeKey.Of("cs", string.Join('\n', File(name).Lines.Select(Text))), made);
        Assert.Contains(('k', "namespace"), File(name).Lines[0].Words);
    }
}
