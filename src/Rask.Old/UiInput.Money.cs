using System.Globalization;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using Rask.Values;

namespace Rask.Old;

// A bound Money draws itself: its amount typed in the reader's marks to its currency's minor unit, and its currency
// beside it — a select of every currency, or the one it is always in as the text after the amount.
public sealed partial class UiInput<T>
{
    // The currency picked in the select before any amount was typed: the field holds no Money yet to keep it in.
    private Currency? _picked;

    private bool IsMoney => Bind is not null && typeof(T) == typeof(Money);

    private Component MoneyBox(UiWithField field)
    {
        var accessor = ExpressionAccessor.Parse(Bind!);
        var held = accessor.Getter() as Money;
        var fixedCurrency = FixedCurrencies.Of(accessor.Target.GetType(), accessor.PropertyName);
        var culture = RaskCulture.Current;
        var currency = fixedCurrency ?? held?.Currency ?? _picked ?? OwnCurrency(culture);
        var format = FormattingCulture.Of(culture).NumberFormat;
        var marks = new MoneyMarks(format.NumberDecimalSeparator[0], Grouping(format), currency.MinorUnit);

        var amount = Marked(Input.Value<decimal?>(held?.Amount).OnChange(Writable(new Callback<decimal?>(typed => Write(typed, currency)))), marks);

        var box = Div.Class(UiInputLook.Root, Class).Data("ui-input", "")[
            amount
                .Data("rask-mask-money", marks.Attribute)
                .Id(field.ControlId)
                .Name(Name)
                .Type(InputType.Text)
                .InputMode(currency.MinorUnit == 0 ? InputMode.Numeric : InputMode.Decimal)
                .Placeholder(Placeholder)
                .Autofocus(Autofocus == true)
                .Disabled(Disabled == true)
                .ReadOnly(ReadOnly == true)
                .Aria(field.Aria)
                .Attributes(Marks(field.Invalid))
                .Class(
                    UiInputLook.Control,
                    UiInputLook.Size(Size ?? Ui.InputSize.Base),
                    UiInputLook.Padding(false, false),
                    UiInputLook.Variant(Variant ?? Ui.InputVariant.Outline),
                    InputClass)
        ];

        Component beside = fixedCurrency is not null
            ? Ui.InputGroupSuffix[currency.Symbol(culture)]
            : Select.Value(currency.Code)
                .OnChange(Writable(new Callback<string>(code => Pick(Currency.Of(code), held))))
                .Disabled(Disabled == true || ReadOnly == true)
                .Aria("label", currency.DisplayName(culture))
                .Attributes(new Dictionary<string, string?>(StringComparer.Ordinal) { ["data-ui-group-target"] = null })
                .Class(UiInputLook.Control, UiInputLook.Size(Size ?? Ui.InputSize.Base), UiInputLook.Outline, UiSelectLook.Native, "w-auto grow-0")[
                    Currency.SupportedValues.Select(c => Option.Key(c.Code).Value(c.Code).Selected(c.Equals(currency))[c.Code])
                ];

        return Div.Class("[:where(&)]:flex [:where(&)]:w-full", UiInputGroup.Fuse).Data("ui-input-group", "")[box, beside];
    }

    // Core's input reads what is typed with these marks, as a .Money() field's: no chain step says them.
    private static HTMLInputElement<decimal?> Marked(HTMLInputElement<decimal?> input, MoneyMarks marks)
    {
        input.Money = marks;
        return input;
    }

    // The typed amount in the field's currency; nothing typed is no Money.
    private async Task Write(decimal? typed, Currency currency)
    {
        var accessor = ExpressionAccessor.Parse(Bind!);
        var money = typed is { } amount ? new Money(amount, currency) : null;
        accessor.Setter(money);
        await Binding.NotifyAndValidateField(Binding.ResolveBindingContext(accessor.Target), accessor.Field).ConfigureAwait(false);
        await AfterBind.Invoke((T)(object?)money!).ConfigureAwait(false);
    }

    // Another currency picked: the amount typed so far is kept, in it.
    private async Task Pick(Currency currency, Money? held)
    {
        _picked = currency;
        if (held is not null)
        {
            await Write(held.Amount, currency).ConfigureAwait(false);
        }
    }

    // The currency of the reader's country, or of the language's main one; euros where neither is known.
    private static Currency OwnCurrency(CultureInfo culture)
    {
        try
        {
            var region = new RegionInfo(FormattingCulture.Of(culture).Name);
            return Currency.TryOf(region.ISOCurrencySymbol, out var own) ? own : Currency.EUR;
        }
        catch (ArgumentException)
        {
            return Currency.EUR;
        }
    }

    // The group mark as one character: a culture's no-break space stays one.
    private static char Grouping(NumberFormatInfo format) =>
        format.NumberGroupSeparator is [var mark, ..] && mark != format.NumberDecimalSeparator[0] ? mark : ' ';
}
