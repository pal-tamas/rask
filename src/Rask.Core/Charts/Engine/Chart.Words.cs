namespace Rask;

public static partial class Chart
{
    /// <summary>How a line goes from one point to the next: recharts' <c>type</c>.</summary>
    public enum CurveType
    {
        /// <summary>Straight.</summary>
        Linear,

        /// <summary>In a curve that never passes a point's height between two of them.</summary>
        Monotone,

        /// <summary>In a natural spline.</summary>
        Natural,

        /// <summary>In steps, half way between two points.</summary>
        Step,

        /// <summary>In steps, at the first of two points.</summary>
        StepBefore,

        /// <summary>In steps, at the second of two points.</summary>
        StepAfter,
    }

    /// <summary>Where a label stands at its mark: recharts' <c>position</c>.</summary>
    public enum LabelPosition
    {
        /// <summary>In the middle of it.</summary>
        Center,

        /// <summary>Over it.</summary>
        Top,

        /// <summary>Under it.</summary>
        Bottom,

        /// <summary>To the left of it.</summary>
        Left,

        /// <summary>To the right of it.</summary>
        Right,

        /// <summary>In it, at its left.</summary>
        InsideLeft,

        /// <summary>In it, at its right.</summary>
        InsideRight,

        /// <summary>In it, at its top.</summary>
        InsideTop,

        /// <summary>In it, at its bottom.</summary>
        InsideBottom,

        /// <summary>Along the arc of a radial bar, where it begins.</summary>
        InsideStart,

        /// <summary>Along the arc of a radial bar, where it ends.</summary>
        InsideEnd,

        /// <summary>Along the arc, past the end of a radial bar.</summary>
        End,

        /// <summary>Outside a slice.</summary>
        Outside,
    }

    /// <summary>Which side of a round chart's radius its numbers stand on: recharts' <c>orientation</c>.</summary>
    public enum Orientation
    {
        /// <summary>After it.</summary>
        Right,

        /// <summary>Before it.</summary>
        Left,

        /// <summary>On it.</summary>
        Middle,
    }

    /// <summary>Whether an axis names its rows or measures them: recharts' <c>type</c>.</summary>
    public enum AxisType
    {
        /// <summary>One place for each row, by its name.</summary>
        Category,

        /// <summary>A scale of numbers.</summary>
        Number,
    }

    /// <summary>Which way a chart's rows go: recharts' <c>layout</c>.</summary>
    public enum Layout
    {
        /// <summary>Beside each other, from left to right.</summary>
        Horizontal,

        /// <summary>One under another, so that a bar lies on its side.</summary>
        Vertical,
    }

    /// <summary>How the series of one stack stand on each other: recharts' <c>stackOffset</c>.</summary>
    public enum StackOffset
    {
        /// <summary>As high as they are together.</summary>
        None,

        /// <summary>As their shares of a whole that always fills the chart.</summary>
        Expand,
    }

    /// <summary>What the lines of a round chart's grid are: recharts' <c>gridType</c>.</summary>
    public enum GridType
    {
        /// <summary>From one row's place straight to the next.</summary>
        Polygon,

        /// <summary>Round.</summary>
        Circle,
    }

    /// <summary>Where a chart's legend stands: recharts' <c>verticalAlign</c>.</summary>
    public enum VerticalAlign
    {
        /// <summary>Under the chart.</summary>
        Bottom,

        /// <summary>Over it.</summary>
        Top,
    }
}
