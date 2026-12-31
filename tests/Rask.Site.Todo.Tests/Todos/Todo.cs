namespace Todos;

public sealed partial record Title(
    string Value)
    : Text(Value, MaxLength: 40);

public partial class Todo
    : Aggregate<TodoId>
{
    public Title Title { get; private set; }

    public bool Done { get; private set; }

    public static Task<Todo> Create(
        Title title) => Create<Todo>(() =>
            new Todo { Title = title });

    public void Complete() => Done = true;

    public void Reopen() => Done = false;

    public new void Delete() =>
        base.Delete();
}
