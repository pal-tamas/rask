namespace Rask;

public abstract partial class Ui
{
    /// <summary>What a one-time code is made of. Letters and digits when unset.</summary>
    public enum InputOTPPattern
    {
        /// <summary>Digits only.</summary>
        Digits,

        /// <summary>Letters only.</summary>
        Chars,

        /// <summary>Letters and digits.</summary>
        DigitsAndChars,
    }
}
