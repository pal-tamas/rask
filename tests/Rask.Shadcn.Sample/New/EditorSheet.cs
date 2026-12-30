namespace Parcels;

/// <summary>The app's own: a form in a sheet over its list, with Cancel and Save. Written once, from shadcn's parts.</summary>
public sealed partial class EditorSheet<T> : Component where T : class
{
    private Func<T, Component?> _fields = static _ => null;

    public required T Model { get; set; }
    public required string Heading { get; set; }
    public required Func<T, Task> OnSubmit { get; set; }
    public required RouteUrl Back { get; set; }

    public EditorSheet<T> this[Func<T, Component?> fields]
    {
        get
        {
            _fields = fields;
            return this;
        }
    }

    protected override Component? Render() =>
        Ui.Sheet.OnClose(() => Go.To(Back))[
            Ui.SheetHeader[Ui.SheetTitle[Heading]],
            Form.Model(Model).ConfirmLeave(Words.LeaveHelp).OnSubmit(Save)[r => [
                _fields(r),
                Ui.SheetFooter[
                    Ui.Button.Submit[Words.Save],
                    Ui.SheetClose[Words.Cancel]]
            ]]
        ];

    private async Task Save(T model)
    {
        await OnSubmit(model);
        Go.To(Back);
    }
}
