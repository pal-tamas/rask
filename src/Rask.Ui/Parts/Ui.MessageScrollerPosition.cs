namespace Rask;

public static partial class Ui
{
    /// <summary>Where a list of messages opens: shadcn's <c>defaultScrollPosition</c>.</summary>
    public enum MessageScrollerPosition
    {
        /// <summary>At the last message.</summary>
        End,

        /// <summary>At the first message.</summary>
        Start,

        /// <summary>At the last message that is an anchor, with the answer under it: a turn too long for the box begins at its top.</summary>
        LastAnchor,
    }
}
