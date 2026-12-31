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
        Form.Model(New).OnSubmit(Add)
            .Class("flex-row gap-2")[
            Ui.Field.Bind(() => New.Title),
            Ui.Button.Submit
                .Class("mt-7")["Add"]],

        Ul[Rows.Select(t => Li.Key(t.Id)[
            Ui.Separator, Row(t)])],

        Todos.Data is []
            ? Ui.Empty["Nothing to do."]
            : Ui.FieldDescription[
                $"{Rows.Count(Open)} left"]
    ];

    Component Row(TodoRead t) => Ui.Item.Xs[
        Ui.Label.Class("flex-1",
            "has-checked:opacity-60")[
            Ui.Checkbox.Checked(t.Done)
                .OnCheckedChange(on => on
                    ? Todo.Complete(t.Id)
                    : Todo.Reopen(t.Id)),
            t.Title],
        Ui.Button.Ghost.IconSm
            .Aria("label", "Delete")
            .OnClick(() =>
                Todo.Delete(t.Id))[
            Lucide.Trash2]];

    static bool Open(TodoRead t) => !t.Done;

    async Task Add()
    {
        await Todo.Create(New);
        New = new();
    }
}
