namespace Rask;

/// <summary>shadcn's <c>InputOTPSlot</c>: one character of the code. Which one is said by where it stands.</summary>
public sealed partial class UiInputOTPSlot : UiBlock
{
    internal int Cell { get; set; }

    /// <summary>Tells every cell which one it is, in the order they are written, through the groups; the number of them.</summary>
    internal static int Count(IEnumerable<Component?> parts, int from = 0) => parts.Aggregate(from, static (at, part) =>
    {
        if (part is UiInputOTPSlot slot)
        {
            slot.Cell = at;
            BuilderRuntime.MarkChanged(slot);
            return at + 1;
        }

        return part is UiPart { Children: { } within } ? Count(within, at) : at;
    });

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (OtpScope.Here is not { } scope)
        {
            return null;
        }

        var letters = scope.Pattern != Ui.InputOTPPattern.Digits;
        return Input.Of<string>().Type(InputType.Text).Id(Cell == 0 ? scope.FirstId : Id).Class(UiLook.InputOtpSlot, "ui-otp-cell", Class).Style(Style).Disabled(scope.Locked).Attributes(Pairs.Of(Pairs.When(scope.Required, "required", null)))
            .TabIndex(Cell == Math.Min(scope.Filled, scope.Total - 1) ? 0 : -1).InputMode(letters ? null : InputMode.Numeric).Autocomplete(Cell == 0 ? "one-time-code" : "off")
            .Aria(Pairs.With(Aria, ("label", RaskStrings.Get(RaskString.OtpCharacter, "Character {0} of {1}", Cell + 1, scope.Total)), Pairs.When(scope.Invalid, "invalid", "true")))
            .Data(Pairs.With(Data, ("slot", "input-otp-slot")));
    }
}
