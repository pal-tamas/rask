namespace Parcels;

/// <summary>The app's own: a form in a sheet over its list, with Cancel and Save. Written once, from shadcn's parts.</summary>
public sealed partial class EditorSheet<T> : Component where T : class
{
    private Func<T, Component?> _fields = static _ => null;

    public required T Model { get; set; }
    public required string Heading { get; set; }
    public required Callback<T> OnSubmit { get; set; }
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
        Ui.Sheet.OnClose(() => Back.Go())[
            Ui.SheetHeader[Ui.SheetTitle[Heading]],
            Form.Model(Model).ConfirmLeave(Words.LeaveHelp).OnSubmit(Save).Class("flex min-h-0 flex-1 flex-col")[
                Ui.FieldGroup.Class("min-h-0 flex-1 overflow-y-auto px-4")[_fields(Model)],
                Ui.SheetFooter[
                    Ui.Button.Submit[Words.Save],
                    Ui.SheetClose[Ui.Button.Outline[Words.Cancel]]]
            ]
        ];

    private async Task Save(T model)
    {
        await OnSubmit.Invoke(model);
        Back.Go();
    }
}
