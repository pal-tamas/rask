using System.Text.RegularExpressions;

namespace TodoApp;

/// <summary>One statement of a file and what it does in the app.</summary>
internal sealed record Lesson(string Key, string Starts, int Lines, string Says);

/// <summary>A line of a file: its words with the kind of each, and the lesson it belongs to.</summary>
internal sealed record SourceLine(int Number, IReadOnlyList<(string Kind, string Text)> Words, Lesson? Lesson);

/// <summary>The file itself, as it was compiled, cut into lines.</summary>
internal sealed partial class SourceFile
{
    public required string Name { get; init; }

    public required IReadOnlyList<SourceLine> Lines { get; init; }

    public static SourceFile Page { get; } = Read("TodosPage.cs",
    [
        new("route", "[Route(", 1, "The address of the page."),
        new("model", "Todo.CreateRequest New", 1, "What the form fills in. Made from Todo.Create."),
        new("read", "Query<List<TodoRead>>", 2, "Read again after every save."),
        new("rows", "List<TodoRead> Rows", 1, "Empty until the first read is here."),
        new("form", "Form.Model(New)", 1, "The form. Add runs when it has no errors."),
        new("field", "Ui.Field.Bind", 1, "Label, input and message in one."),
        new("submit", "Ui.Button.Submit", 1, "Sends the form."),
        new("list", "Ui.ItemGroup[", 1, "One row for each todo."),
        new("left", "Todos.Data is []", 3, "Counted again."),
        new("row", "Component Row", 2, "A row, and which todo it is."),
        new("tick", "Ui.Checkbox", 3, "Your tick, handed to the todo."),
        new("remove", "Ui.Button.Ghost", 2, "Asks the todo to go."),
        new("save", "await Todo.Create", 2, "Asks for a new todo."),
    ]);

    public static SourceFile Aggregate { get; } = Read("Todo.cs",
    [
        new("rule", "public sealed partial record Title", 3, "The title's own rule."),
        new("todo", "public partial class Todo", 2, "A todo. Its table and its id come from here."),
        new("title", "public Title Title", 1, "Nobody outside can write it."),
        new("done", "public bool Done", 1, "Nobody outside can write it."),
        new("create", "public static Task<Todo> Create", 3, "Made, and stored in the database."),
        new("ticked", "public void Tick", 2, "Changed and saved, in one step."),
        new("gone", "public new void Delete", 2, "A todo may be deleted, because this says so."),
    ]);

    private static SourceFile Read(string name, Lesson[] lessons)
    {
        using var stream = typeof(SourceFile).Assembly.GetManifestResourceStream("raksrc/" + name)!;
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd().TrimEnd().Split('\n');
        var lines = new List<SourceLine>();
        for (var at = 0; at < text.Length; at++)
        {
            var here = lessons.FirstOrDefault(l => Enumerable.Range(0, l.Lines).Any(back => at - back >= 0 && text[at - back].TrimStart().StartsWith(l.Starts, StringComparison.Ordinal)));
            lines.Add(new SourceLine(at + 1, [.. Cut(text[at])], here));
        }

        return new SourceFile { Name = name, Lines = lines };
    }

    private static IEnumerable<(string Kind, string Text)> Cut(string line)
    {
        foreach (Match word in Words().Matches(line))
        {
            var kind = word.Groups["string"].Success ? "str" : word.Groups["key"].Success ? "key" : word.Groups["type"].Success ? "typ" : word.Groups["name"].Success ? "nam" : "pun";
            yield return (kind, word.Value);
        }
    }

    [GeneratedRegex("""(?<string>\$?"[^"]*")|(?<key>\b(?:namespace|public|sealed|partial|record|class|static|void|bool|string|new|get|set|private|protected|override|return|async|await|var|is|base)\b)|(?<type>\b[A-Z]\w*)|(?<name>\b\w+)|(?<rest>\s+|.)""")]
    private static partial Regex Words();
}
