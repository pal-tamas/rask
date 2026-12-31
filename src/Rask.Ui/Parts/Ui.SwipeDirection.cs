namespace Rask;

public abstract partial class Ui
{
    /// <summary>The way a swipe goes, and with it the side of the screen a drawer stands on: one that is swiped down stands at the foot.</summary>
    public enum SwipeDirection
    {
        /// <summary>To the top.</summary>
        Up,
        /// <summary>To the right.</summary>
        Right,
        /// <summary>To the foot.</summary>
        Down,
        /// <summary>To the left.</summary>
        Left,
    }
}
