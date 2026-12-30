using Rask.Values;

namespace Rask;

/// <summary>shadcn's <c>Input</c> over a member.</summary>
/// <remarks>
///     A <c>decimal</c> is typed in the reader's marks (<c>1 234,50</c> in Hungarian), to the decimals its rule allows. A <c>Money</c> stands in an
///     <c>InputGroup</c> with its currency after it: the one it is always in, or a list to choose it from.
/// </remarks>
/// <typeparam name="T">The member's type: the text is read as one, and shown as one.</typeparam>
[RaskChainEntry("UiInput")]
public sealed partial class UiBoundInput<T> : UiBoundTextInput<T>
{
    // The form the member belongs to, as the last render found it, and the currency picked before any amount was typed.
    private EditContext? _form;
    private Currency? _picked;

    /// <inheritdoc />
    protected override Component? Render() => typeof(T) == typeof(Money) ? Amount() : base.Render();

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
        var input = Input.Value<decimal?>(held?.Amount).OnChange((decimal? typed) => Write(typed, currency)).Id(ControlId).Type(InputType.Text)
            .InputMode(currency.MinorUnit == 0 ? InputMode.Numeric : InputMode.Decimal).Class(UiLook.Input, UiLook.InputGroupInput)
            .Data(("slot", "input-group-control"), ("rask-mask-money", marks.Attribute)).Placeholder(Placeholder).Autofocus(Autofocus == true).Disabled(locked).ReadOnly(ReadOnly == true)
            .Aria(Pairs.Of(
                Pairs.When(scope?.DescribedBy is not null, "describedby", scope?.DescribedBy), Pairs.When(scope?.Invalid == true, "invalid", "true"),
                Pairs.When(scope?.Required == true, "required", "true")));
        input.Money = marks;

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
        return IsLocked ? Task.CompletedTask : FormCommit.CommitAsync(this, accessor, context ?? _form, typed is { } amount ? (T)(object)new Money(amount, currency) : default!);
    }

    // Another currency: the amount typed so far is kept, in it.
    private Task Pick(Currency currency)
    {
        _picked = currency;
        return (object?)FormCommit.Resolve(this).Current is Money held ? Write(held.Amount, currency) : Task.CompletedTask;
    }
}
