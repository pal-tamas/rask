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
        new("route", "[Route(", 1, "The page's address."),
        new("model", "Todo.CreateRequest New", 1, "What the form fills in, made from Todo.Create."),
        new("read", "Query<List<TodoRead>>", 2, "Reads the todos again after every save."),
        new("rows", "List<TodoRead> Rows", 1, "Empty until the first read is here."),
        new("form", "Form.Model(New)", 2, "The form. It runs Add once nothing is wrong."),
        new("field", "Ui.Field.Bind", 1, "The label, the input and its message."),
        new("submit", "Ui.Button.Submit", 2, "Sends the form."),
        new("list", "Ul[Rows", 2, "Draws a row for each todo."),
        new("left", "Todos.Data is []", 4, "Counts what is left."),
        new("row", "Component Row", 1, "One row, and which todo it is."),
        new("tick", "Ui.Checkbox", 4, "Your tick asks the todo to change."),
        new("remove", "Ui.Button.Ghost", 5, "Asks the todo to go."),
        new("save", "await Todo.Create", 2, "Asks for a new todo, then clears the form."),
    ]);

    public static SourceFile Aggregate { get; } = Read("Todo.cs",
    [
        new("rule", "public sealed partial record Title", 3, "The rule: a title has 40 characters at most."),
        new("todo", "public partial class Todo", 2, "A todo. Its table and its id come from here."),
        new("title", "public Title Title", 1, "Read by all, written only in here."),
        new("done", "public bool Done", 1, "Read by all, written only in here."),
        new("create", "public static Task<Todo> Create", 3, "Makes the todo and stores it."),
        new("complete", "public void Complete", 1, "Changes the todo and saves it."),
        new("reopen", "public void Reopen", 1, "Changes the todo and saves it."),
        new("gone", "public new void Delete", 2, "Deletes the todo from the database."),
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
