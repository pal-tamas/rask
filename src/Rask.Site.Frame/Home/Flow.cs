namespace Rask.Site.Frame;

/// <summary>Something a reader of the app does, and the statements that do it, in order.</summary>
internal sealed record Flow(string Name, IReadOnlyList<Step> Steps)
{
    public static IReadOnlyList<Flow> All { get; } =
    [
        new("Add a todo",
        [
            new("field", "The title is typed into its field."),
            new("save", "Add asks for a new todo."),
            new("create", "The todo is made and stored."),
            new("read", "The page reads the todos again."),
            new("list", "Each one is drawn as a row."),
            new("left", "What is left is counted."),
        ]),
        new("Tick it off",
        [
            new("tick", "The tick asks the todo to change."),
            new("complete", "The todo changes and is stored."),
            new("read", "The page reads the todos again."),
            new("left", "What is left is counted."),
        ]),
        new("Type a title that is too long",
        [
            new("rule", "A title has 40 characters at most."),
            new("form", "The form does not run Add."),
            new("field", "The field says why, under the input."),
        ]),
        new("Delete it",
        [
            new("remove", "The button asks the todo to go."),
            new("gone", "The todo is deleted."),
            new("read", "The page reads the todos again."),
        ]),
    ];
}
