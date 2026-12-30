namespace Rask;

/// <summary>What the cells of a one-time code are told of it.</summary>
internal sealed record OtpScope(string FirstId, int Total, int Filled, bool Locked, bool Invalid, bool Required, Ui.InputOTPPattern? Pattern)
{
    internal static OtpScope? Here => Context.Get<OtpScope>();
}
