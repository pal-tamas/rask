namespace Parcels.Docs;

public sealed partial class InputOtpInvalidExample : Component
{
    private string Code { get; set; } = "000000";

    protected override Component? Render() =>
        Ui.InputOTP.Bind(() => Code)[
            Pair(), Ui.InputOTPSeparator, Pair(), Ui.InputOTPSeparator, Pair()
        ];

    private static Component Pair() => Ui.InputOTPGroup[Ui.InputOTPSlot.Aria("invalid", "true"), Ui.InputOTPSlot.Aria("invalid", "true")];
}
