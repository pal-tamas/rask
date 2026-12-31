namespace Rask;

public abstract partial class Ui
{
    /// <summary>Whether a slider lies or stands.</summary>
    public enum SliderOrientation
    {
        /// <summary>From the start to the end. The one it is when nothing is said.</summary>
        Horizontal,

        /// <summary>From the bottom to the top.</summary>
        Vertical,
    }
}
