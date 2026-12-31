namespace Rask;

public static partial class Ui
{
    /// <summary>Where the toasts stand: sonner's <c>position</c>. Unset, it is <c>bottom-right</c>. On a phone they are as wide as the screen, at its top or its bottom.</summary>
    public enum ToasterPosition
    {
        /// <summary><c>top-left</c></summary>
        TopLeft,

        /// <summary><c>top-center</c></summary>
        TopCenter,

        /// <summary><c>top-right</c></summary>
        TopRight,

        /// <summary><c>bottom-left</c></summary>
        BottomLeft,

        /// <summary><c>bottom-center</c></summary>
        BottomCenter,

        /// <summary><c>bottom-right</c></summary>
        BottomRight,
    }
}
