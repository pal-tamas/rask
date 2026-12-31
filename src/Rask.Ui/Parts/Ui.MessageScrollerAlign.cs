namespace Rask;

public static partial class Ui
{
    /// <summary>Where in the box a message is brought to.</summary>
    public enum MessageScrollerAlign
    {
        /// <summary>Its top at the top of the box.</summary>
        Start,

        /// <summary>In the middle.</summary>
        Center,

        /// <summary>Its foot at the foot of the box.</summary>
        End,

        /// <summary>The shortest way: one that is seen whole stays where it is.</summary>
        Nearest,
    }
}
