using System.Runtime.CompilerServices;
using Rask.Values;

namespace Rask;

/// <summary>shadcn's <c>Input</c> over a member.</summary>
/// <remarks>
///     A <c>decimal</c> is typed in the reader's marks (<c>1 234,50</c> in Hungarian), to the decimals its rule allows. A <c>Money</c> stands in an
///     <c>InputGroup</c> with its currency after it: the one it is always in, or a list to choose it from. A day is typed as its reader writes one
///     (<c>2027. 01. 05.</c>, <c>20270105</c>, <c>01.05</c>), with a calendar behind the icon, and a moment has its time beside it; <c>.Type(InputType.Date)</c> is
///     the browser's own.
/// </remarks>
/// <typeparam name="T">The member's type: the text is read as one, and shown as one.</typeparam>
[RaskChainEntry("UiInput")]
public sealed partial class UiBoundInput<T> : UiBoundTextInput<T>
{
    private protected override HTMLInputElement<T> Shown(HTMLInputElement<T> input) => UiInput.Drawn(input, Class);

    // The time typed beside a day field before there is a day to put it on.
    private readonly StrongBox<TimeOnly?> _waiting = new();

    // The form the member belongs to, as the last render found it, and the currency picked before any amount was typed.
    private EditContext? _form;
    private Currency? _picked;

    /// <inheritdoc />
    protected override Component? Render() => (typeof(T), Type) switch
    {
        ({ } type, _) when type == typeof(Money) => Amount(),
        ({ } type, null) when ReaderDays.Are(type) => Typed(moments: false),
        ({ } type, null) when ReaderDays.AreMoments(type) => Div.Class("ui-date-time")[Typed(moments: true), DayTime.Ask(DayTimeAsk.Of(this, _form, Current(), _waiting, IsLocked, Take))],
        _ => base.Render(),
    };

    // shadcn's "Input" recipe of a date picker: the day is typed as its reader writes one, or picked from the calendar behind the icon.
    private Component Typed(bool moments)
    {
        var (_, context, current) = FormCommit.Resolve(this);
        _form = context ?? _form;
        var (day, time) = ReaderDays.Parts(current);
        var (locked, scope) = (IsLocked, FieldScope.For(ControlId));
        // Read as the field is left: the day is spelled out, and the calendar is on it, before anything else is done.
        var input = Bind is { } bind ? Input.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live).Blur(Live != true) : Input.Value(Value).OnChange(OnChange);
        if (moments)
        {
            input.Days = new ReaderDays(Bind is { } moment ? ExpressionAccessor.Parse(moment) : null, _waiting);
        }

        var name = RaskStrings.Get(RaskString.DatePickerPlaceholder, "Pick a date");
        return Ui.InputGroup.Class(Class).Data(Pairs.Of(Pairs.When(locked, "disabled", "true")))[
            input.Id(ControlId).Type(InputType.Text).Class(UiLook.Input, UiLook.InputGroupInput).Data(("slot", "input-group-control"), ("rask-day-typed", "")).Placeholder(Placeholder ?? DisplayNames.PromptOf(Bind))
                .Autofocus(Autofocus == true).Autocomplete(Autocomplete ?? "off").Disabled(locked).ReadOnly(ReadOnly == true).Aria("describedby", scope?.DescribedBy),
            Ui.InputGroupAddon.InlineEnd[
                DayPopup.Ask(new DayPopupAsk
                {
                    Opener = Ui.InputGroupButton.IconXs.Disabled(locked || ReadOnly == true).Aria("label", name)[Lucide.Calendar], Name = name, Day = day, Keeps = !Answers.MayBeNone(typeof(T), Bind),
                    Last = DayWriting.Last(Bind), Align = Ui.Align.End, Gap = 10, Shift = -8,
                    Pick = picked => Take(DayWriting.Spelled(typeof(T), picked, time ?? _waiting.Value)),
                })
            ]
        ];
    }

    private Task Take(string spelled) => IsLocked || ReadOnly == true ? Task.CompletedTask : DayWriting.Write(this, _form, spelled);

    private Component Amount()
    {
        var (accessor, context, current) = FormCommit.Resolve(this);
        _form = context ?? _form;
        var held = (object?)current as Money;
        var only = accessor is null ? null : FixedCurrencies.Of(accessor.Target.GetType(), accessor.PropertyName);
        var currency = only ?? held?.Currency ?? _picked ?? NumberMarks.OwnCurrency();
        var marks = NumberMarks.Of(currency.MinorUnit);
        var locked = IsLocked;
        var scope = FieldScope.For(ControlId);
        var input = NumberMarks.On(Input.Value<decimal?>(held?.Amount).OnChange((decimal? typed) => Write(typed, currency)), marks).Id(ControlId).Type(InputType.Text).Class(UiLook.Input, UiLook.InputGroupInput)
            .Data(("slot", "input-group-control"), ("rask-mask-money", marks.Attribute)).Placeholder(Placeholder).Autofocus(Autofocus == true).Disabled(locked).ReadOnly(ReadOnly == true)
            .Aria(Pairs.Of(
                Pairs.When(scope?.DescribedBy is not null, "describedby", scope?.DescribedBy), Pairs.When(scope?.Invalid == true, "invalid", "true"),
                Pairs.When(scope?.Required == true, "required", "true")));

        return Div.Class(UiLook.InputGroup, Class).Role("group").Data(Pairs.Of(("slot", "input-group"), Pairs.When(locked, "disabled", "true")))[
            input,
            Div.Class(UiLook.InputGroupAddon, "ui-input-group-addon-align-inline-end").Data(("slot", "input-group-addon"), ("align", "inline-end"))[
                only is not null || ReadOnly == true
                    ? Ui.InputGroupText[currency.Symbol(CultureInfo.CurrentCulture)]
                    : Select.Value(currency.Code).OnChange((string code) => Pick(Currency.Of(code))).Disabled(locked).Aria("label", currency.DisplayName(CultureInfo.CurrentCulture)).Class("ui-money-currency")[
                        Currency.SupportedValues.Select(static c => Option.Key(c.Code).Value(c.Code)[c.Code])]
            ]
        ];
    }

    // The typed amount in the field's currency; nothing typed is no money.
    private Task Write(decimal? typed, Currency currency)
    {
        var (accessor, context, _) = FormCommit.Resolve(this);
        var money = typed is { } amount ? new Money(amount, currency) : null;
        return IsLocked ? Task.CompletedTask : FormCommit.CommitAsync(this, accessor, context ?? _form, (T)(object)money!);
    }

    // Another currency: the amount typed so far is kept, in it.
    private Task Pick(Currency currency)
    {
        _picked = currency;
        return (object?)FormCommit.Resolve(this).Current is Money held ? Write(held.Amount, currency) : Task.CompletedTask;
    }
}
