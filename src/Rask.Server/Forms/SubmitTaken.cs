using Rask.Core.Authentication;

namespace Rask.Server.Forms;

/// <summary>What came of a form's events while they ran with no browser behind them: where the handler sent the reader, and whether it ran to its end.</summary>
internal sealed class SubmitTaken
{
    /// <summary>The address the answer leads to, as a <c>Location</c> says it; null when the handler stayed on the page.</summary>
    internal string? SentTo { get; private set; }

    /// <summary>The sign-in, sign-out or tenant choice the answer writes.</summary>
    internal AuthInstruction? SignIn { get; private set; }

    /// <summary>The submit's handler came back.</summary>
    internal bool IsOver { get; private set; }

    /// <summary>One handler came back. Answers whether the events behind it still run: once one has sent the reader on, they are a page's that is left.</summary>
    internal bool Ended(bool isLast, string? sentTo, AuthInstruction? signIn)
    {
        IsOver |= isLast;
        (SentTo, SignIn) = (sentTo ?? SentTo, signIn ?? SignIn);
        return SentTo is null && SignIn is null;
    }
}
