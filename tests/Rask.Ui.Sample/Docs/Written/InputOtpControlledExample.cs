namespace Parcels.Docs;

public sealed partial class InputOtpControlledExample : Component
{
    private string Code { get; set; } = "";

    protected override Component? Render() =>
        Div.Class("space-y-2")[
            Ui.InputOTP.Value(Code).OnChange(typed => Code = typed).MaxLength(6),
            Div.Class("text-center text-sm")[Code.Length == 0 ? "Enter your one-time password." : $"You entered: {Code}"]
        ];
}
