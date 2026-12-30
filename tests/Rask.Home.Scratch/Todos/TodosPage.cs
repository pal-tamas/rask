namespace Todos;

[Route("/todos")]
public partial class TodosPage : Component
{
    Todo.CreateRequest New = new();

    Query<List<TodoRead>> Todos => Query(
        () => Todo.OrderBy(t => t.Id));

    List<TodoRead> Rows => Todos.Data ?? [];

    protected override Component? Render()
    => [
        Form.Model(New).OnSubmit(Add)[
            Ui.Field.Bind(() => New.Title),
            Ui.Button.Submit["Add"]],

        Ui.ItemGroup[Rows.Select(Row)],

        Todos.Data is []
            ? Ui.Empty["Nothing to do."]
            : P[$"{Rows.Count(Open)} left"]
    ];

    Component Row(TodoRead t) => Ui.Item.Xs
        .Key(t.Id)[
        Ui.Label.Class("flex-1")[
            Ui.Checkbox.Checked(t.Done)
                .OnCheckedChange(done =>
                    Todo.Tick(t.Id, done)),
            t.Title],
        Ui.Button.Ghost.OnClick(() =>
            Todo.Delete(t.Id))["Delete"]];

    static bool Open(TodoRead t) => !t.Done;

    async Task Add()
    {
        await Todo.Create(New);
        New = new();
    }
}
