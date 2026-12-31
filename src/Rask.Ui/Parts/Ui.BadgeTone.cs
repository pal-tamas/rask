namespace Rask;

public static partial class Ui
{
    /// <summary>How something stands, read at a glance: shadcn's badge page's "Custom Colors" in green, amber and red. <c>Ui.Badge.Good["Filed"]</c></summary>
    public enum BadgeTone
    {
        /// <summary>Green: it is done, or well.</summary>
        Good,
        /// <summary>Amber: it wants a look.</summary>
        Warning,
        /// <summary>Red: it went wrong.</summary>
        Bad,
    }
}
