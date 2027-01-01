using System.Linq.Expressions;
using Rask.Core.Forms;

namespace Parcels;

/// <summary>
///     A day written out from shadcn's own parts: an input group with the typed day, and the calendar in a popover beside it, two controls over one
///     member in one field.
/// </summary>
[Route("/days-by-hand")]
public sealed partial class DaysByHandPage : Component
{
    private readonly Booking _booking = new();
    private int _saved;

    protected override Component? Render() => Main.Class("grid max-w-sm gap-4 p-6")[
        Form.Model(_booking).OnSubmit(() => _saved++)[
            Ui.Field.Bind(() => _booking.Day)[HandDay.Bind(() => _booking.Day)],
            Ui.Button.Submit.Id("save")["Save"]],
        P.Id("saved")[$"saved={_saved}"],
        P.Id("picked")[$"picked={_booking.Day:yyyy-MM-dd}"]];

    private sealed class Booking
    {
        public DateOnly Day { get; set; }
    }
}

/// <summary>The input group, the popover and the calendar over one member, as an app writes them by hand.</summary>
public sealed partial class HandDay : Component, IFormControl<DateOnly>
{
    private bool _open;

    public Expression<Func<DateOnly>>? Bind { get; set; }
    public Validator<DateOnly>? Validate { get; set; }
    public Callback<DateOnly> AfterBind { get; set; }
    public DateOnly Value { get; set; }
    public Callback<DateOnly> OnChange { get; set; }

    protected override Component? Render() =>
        Ui.InputGroup[
            Ui.InputGroupInput.Bind(Bind!).Type(InputType.Text).Id(FieldScope.Here?.ControlId).Autocomplete("off").Data("rask-day-typed", ""),
            Ui.InputGroupAddon.InlineEnd[
                Ui.Popover.Open(_open).OnOpenChange(open => _open = open)[
                    Ui.PopoverTrigger[Ui.InputGroupButton.IconXs.Aria("label", "Calendar")[Lucide.Calendar]],
                    Ui.PopoverContent.Align(Ui.Align.End)[
                        Ui.Calendar.Bind(Bind!).Id(FieldScope.Here?.ControlId + "-days").AfterBind(_ => _open = false)]]]];
}

/// <summary>The same with a day that may be empty, a rule of the page's own, and the typed day sent as it is typed.</summary>
[Route("/days-by-hand-live")]
public sealed partial class DaysByHandLivePage : Component
{
    private readonly Booking _booking = new();
    private int _saved;

    protected override Component? Render() => Main.Class("grid max-w-sm gap-4 p-6")[
        Form.Model(_booking).OnSubmit(() => _saved++)[
            Ui.Field.Bind(() => _booking.Day)[HandDayLive.Bind(() => _booking.Day).Validate(static day => day is null ? ["Pick a day."] : [])],
            Ui.Button.Submit.Id("save")["Save"]],
        P.Id("saved")[$"saved={_saved}"],
        P.Id("picked")[$"picked={_booking.Day:yyyy-MM-dd}"]];

    private sealed class Booking
    {
        public DateOnly? Day { get; set; }
    }
}

/// <summary>The input group, the popover and the calendar over one member that may be empty, the typed day sent as it is typed.</summary>
public sealed partial class HandDayLive : Component, IFormControl<DateOnly?>
{
    private bool _open;

    public Expression<Func<DateOnly?>>? Bind { get; set; }
    public Validator<DateOnly?>? Validate { get; set; }
    public Callback<DateOnly?> AfterBind { get; set; }
    public DateOnly? Value { get; set; }
    public Callback<DateOnly?> OnChange { get; set; }

    protected override Component? Render() =>
        Ui.InputGroup[
            Ui.InputGroupInput.Bind(Bind!).Validate(Validate).Live().Type(InputType.Text).Id(FieldScope.Here?.ControlId).Autocomplete("off").Data("rask-day-typed", ""),
            Ui.InputGroupAddon.InlineEnd[
                Ui.Popover.Open(_open).OnOpenChange(open => _open = open)[
                    Ui.PopoverTrigger[Ui.InputGroupButton.IconXs.Aria("label", "Calendar")[Lucide.Calendar]],
                    Ui.PopoverContent.Align(Ui.Align.End)[
                        Ui.Calendar.Bind(Bind!).Validate(Validate).Id(FieldScope.Here?.ControlId + "-days").AfterBind(_ => _open = false)]]]];
}

/// <summary>The day of an app's own component between the field and the two controls: a day that may be empty, the form's rule on the typed day only, the calendar handed none.</summary>
[Route("/days-by-hand-bare")]
public sealed partial class DaysByHandBarePage : Component
{
    private readonly Booking _booking = new();
    private int _saved;

    protected override Component? Render() => Main.Class("grid max-w-sm gap-4 p-6")[
        Form.Model(_booking).OnSubmit(() => _saved++)[
            Ui.Field.Bind(() => _booking.Day)[HandDayBare.Bind(() => _booking.Day).Validate(static day => day is null ? ["Pick a day."] : [])],
            Ui.Button.Submit.Id("save")["Save"]],
        P.Id("saved")[$"saved={_saved}"],
        P.Id("picked")[$"picked={_booking.Day:yyyy-MM-dd}"]];

    private sealed class Booking
    {
        public DateOnly? Day { get; set; }
    }
}

/// <summary>The typed day carries the rule; the calendar beside it is bound to the member and given none.</summary>
public sealed partial class HandDayBare : Component, IFormControl<DateOnly?>
{
    private bool _open;

    public Expression<Func<DateOnly?>>? Bind { get; set; }
    public Validator<DateOnly?>? Validate { get; set; }
    public Callback<DateOnly?> AfterBind { get; set; }
    public DateOnly? Value { get; set; }
    public Callback<DateOnly?> OnChange { get; set; }

    protected override Component? Render() =>
        Ui.InputGroup[
            Ui.InputGroupInput.Bind(Bind!).Validate(Validate).Type(InputType.Text).Id(FieldScope.Here?.ControlId).Autocomplete("off").Data("rask-day-typed", ""),
            Ui.InputGroupAddon.InlineEnd[
                Ui.Popover.Open(_open).OnOpenChange(open => _open = open)[
                    Ui.PopoverTrigger[Ui.InputGroupButton.IconXs.Aria("label", "Calendar")[Lucide.Calendar]],
                    Ui.PopoverContent.Align(Ui.Align.End)[
                        Ui.Calendar.Bind(Bind!).Id(FieldScope.Here?.ControlId + "-days").AfterBind(_ => _open = false)]]]];
}
