using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Rask.Core.Forms;
using static Rask.Markup;

namespace Rask;

// A range drawn by a bound field: two controls of the ends' kind under one label, each bound to its end of the range
// member (`() => m.Km.Start`, `() => m.Km.End`) and each saying its own message — the generated model's live end rule
// files a backwards end under Km.End.
internal static class UiBoundRange
{
    private const string Ends = "grid grid-cols-2 gap-3";

    // One control per end type: a number input, a day picker, a moment.
    private static readonly Dictionary<Type, Func<End, Component>> Controls = new()
    {
        [typeof(int)] = Number<int>,
        [typeof(int?)] = Number<int?>,
        [typeof(long)] = Number<long>,
        [typeof(long?)] = Number<long?>,
        [typeof(decimal)] = Number<decimal>,
        [typeof(decimal?)] = Number<decimal?>,
        [typeof(double)] = Number<double>,
        [typeof(double?)] = Number<double?>,
        [typeof(DateOnly)] = Day,
        [typeof(DateOnly?)] = Day,
        [typeof(DateTime)] = Moment<DateTime>,
        [typeof(DateTime?)] = Moment<DateTime?>,
        [typeof(DateTimeOffset)] = Moment<DateTimeOffset>,
        [typeof(DateTimeOffset?)] = Moment<DateTimeOffset?>,
    };

    // ValueEnd<T>, opened from a real call so the trimmer can follow it.
    private static readonly System.Reflection.MethodInfo ValueEndMethod =
        new Func<End, Component>(ValueEnd<object>).Method.GetGenericMethodDefinition();

    internal static Component Draw(Component owner, LambdaExpression bind, FieldShape shape, UiBoundLook look)
    {
        var id = UiFieldId.Derive(owner, null, bind, look.Label);
        var ends = shape with { Kind = shape.Ends ?? FieldKind.Number };
        var start = Control(new End(bind, EndOf(bind, shape.Start ?? throw UiBoundMember.NoEnds(bind)), id + "-start", ends, look));
        var end = Control(new End(bind, EndOf(bind, shape.End ?? throw UiBoundMember.NoEnds(bind)), id + "-end", ends, look));

        return UiWithField.For(new UiBoundRangeField(id + "-start", bind, look), saysMessages: false)
            .Wrap(Div.Class(Ends).Data("ui-field-range", "")[start, end]);
    }

    private static UiField Control(End end)
    {
        var control = Controls.TryGetValue(end.Member.Type, out var draw)
            ? draw(end)
            : HeldEnd(end) ?? throw UiBoundMember.NoControlFor(end.Range, end.Member.Type);

        // Each end in a field of its own, so its message is said under it and its control is described by it.
        // The range's one label names the field; an end's own [Display] does not label it again.
        var field = (UiField)Ui.Field[control, end.Look.ShowValidation == false ? null : Ui.Error];
        field.NamesBound = false;
        return field;
    }

    // The end's member on the range the field is bound to. Its Start and End stay in a trimmed app: the generated
    // model's own end rules read them.
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "A range's ends are read by the generated model's own rules, so the trimmer keeps them.")]
    private static MemberExpression EndOf(LambdaExpression bind, string member)
    {
        var range = bind.Body;
        while (range is UnaryExpression { NodeType: ExpressionType.Convert } convert)
        {
            range = convert.Operand;
        }

        return Expression.Property(range, member);
    }

    // An end that is a value object of one value — a DayRange's RegistrationDay, a MomentRange's moment, as a model's
    // draft holds them — drawn as a field bound to it alone would be: the moment's pickers, the day's input.
    [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "Closed over a value object a module initializer registered, a class the app keeps.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Closed over a class: the shared canonical code, no new instantiation.")]
    private static Component? HeldEnd(End end) =>
        end.Member.Type.IsClass && Rask.Values.ValueFields.Of(end.Member.Type) is not null
            ? (Component?)ValueEndMethod.MakeGenericMethod(end.Member.Type).Invoke(null, [end])
            : null;

    private static Component ValueEnd<T>(End end) =>
        UiBoundControl.Draw(end.Bind<T>(), end.Shape, end.Look with { Label = null, Description = null }, null);

    private static UiInput<T> Number<T>(End end) =>
        UiBoundControl.Numbered(UiBoundControl.Input(end.Bind<T>(), end.Look with { Label = null, Description = null }), end.Shape)
            .Id(end.Id);

    private static UiDatePicker Day(End end) =>
        UiBoundControl.DayPicker(end.Member.Type == typeof(DateOnly) ? end.Bind<DateOnly>() : end.Bind<DateOnly?>(), end.Shape)
            .Id(end.Id)
            .Placeholder(end.Look.Placeholder)
            .ShowValidation(end.Look.ShowValidation)
            .Disabled(end.Look.Locked)
            .Live(end.Look.Timing.Live);

    private static UiDayAndTime<T> Moment<T>(End end) =>
        Ui.DayAndTime.Bind(end.Bind<T>())
            .Id(end.Id)
            .ShowValidation(end.Look.ShowValidation)
            .Disabled(end.Look.Locked)
            .Live(end.Look.Timing.Live);

    // One end of the range: its member, the control's id, and the range's shape with the ends' kind.
    private sealed record End(LambdaExpression Range, MemberExpression Member, string Id, FieldShape Shape, UiBoundLook Look)
    {
        internal Expression<Func<T>> Bind<T>() => Expression.Lambda<Func<T>>(Member);
    }
}
