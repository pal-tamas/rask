using System.Globalization;

namespace Rask.Site.Frame;

/// <summary>The file itself, as it was compiled, cut into lines, with the colours the docs' code has: made with theirs (scripts/docs/colour.cs), not here.</summary>
internal sealed class SourceFile
{
    public required string Name { get; init; }

    public required IReadOnlyList<SourceLine> Lines { get; init; }

    /// <summary>What of it is explained.</summary>
    public required IReadOnlyList<Lesson> Lessons { get; init; }

    public static SourceFile Page { get; } = Read("TodosPage.cs",
    [
        new("route", "[Route(", 1, "The page's address."),
        new("model", "Todo.CreateRequest New", 1, "What the form fills in, made from Create."),
        new("read", "Query<List<TodoRead>>", 2, "Reads the todos again after every save."),
        new("rows", "List<TodoRead> Rows", 1, "Empty until the first read is here."),
        new("form", "Form.Model(New)", 2, "The form. It runs Add once nothing is wrong."),
        new("field", "Ui.Field.Bind", 1, "The label, the input and its message."),
        new("submit", "Ui.Button.Submit", 2, "Sends the form."),
        new("list", "Ul[Rows", 2, "Draws a row for each todo."),
        new("left", "Todos.Data is []", 4, "Counts what is left."),
        new("row", "Component Row", 1, "One row, and which todo it is."),
        new("tick", "Ui.Checkbox", 4, "The tick asks the todo to change."),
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
        var text = Resource("raksrc/" + name).TrimEnd();
        var colours = Resource("home/colours.txt").Split('\n').First(line => line.StartsWith(name + " ", StringComparison.Ordinal)).Split(' ')[2];
        var words = Coloured(text, colours);
        var starts = text.Split('\n');
        var lines = new List<SourceLine>();
        for (var at = 0; at < starts.Length; at++)
        {
            var here = lessons.FirstOrDefault(l => Enumerable.Range(0, l.Lines).Any(back => at - back >= 0 && starts[at - back].TrimStart().StartsWith(l.Starts, StringComparison.Ordinal)));
            lines.Add(new SourceLine(at + 1, words[at], here));
        }

        return new SourceFile { Name = name, Lines = lines, Lessons = lessons };
    }

    // The runs over the file, `k6_1t4`, line by line: a kind and how many characters it has.
    private static List<List<(char Kind, string Text)>> Coloured(string text, string runs)
    {
        var lines = new List<List<(char Kind, string Text)>> { new() };
        var from = 0;
        for (var at = 0; at < runs.Length;)
        {
            var kind = runs[at++];
            var digits = at;
            while (at < runs.Length && char.IsAsciiDigit(runs[at]))
            {
                at++;
            }

            var length = int.Parse(runs.AsSpan(digits, at - digits), CultureInfo.InvariantCulture);
            var parts = text.Substring(from, length).Split('\n');
            from += length;
            for (var part = 0; part < parts.Length; part++)
            {
                if (part > 0)
                {
                    lines.Add([]);
                }

                if (parts[part].Length > 0)
                {
                    lines[^1].Add((kind, parts[part]));
                }
            }
        }

        return lines;
    }

    private static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(SourceFile).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }
}
