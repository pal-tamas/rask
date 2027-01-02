namespace Rask;

/// <summary>What a combobox or a select says to the list engine: its rows, its answers, and where they go.</summary>
internal sealed record PickerAsk
{
    /// <summary>The control's id: its input's, or its button's.</summary>
    internal required string ControlId { get; init; }

    /// <summary>The rows; null where they are written as items.</summary>
    internal IOffered? Items { get; init; }

    /// <summary>What it holds now.</summary>
    internal required Func<IReadOnlyList<object?>> Current { get; init; }

    /// <summary>Takes new answers.</summary>
    internal required Func<IReadOnlyList<object?>, Task> Commit { get; init; }

    /// <summary>Whether it holds several answers.</summary>
    internal bool Many { get; init; }

    /// <summary>Whether choosing nothing is an answer, so what is chosen can be cleared.</summary>
    internal bool Clears { get; init; }

    /// <summary>Whether nobody may change it here.</summary>
    internal bool Locked { get; init; }

    /// <summary>Whether it is a select: a button over a list with nothing to type into.</summary>
    internal bool Select { get; init; }

    /// <summary>Whether what is picked is the browser's to keep, for nothing here asks what it is (rask-hooks/own-pick.ts).</summary>
    internal bool Own { get; init; }

    /// <summary>Shown while nothing is chosen.</summary>
    internal string? Placeholder { get; init; }

    /// <summary>What it is bound to, as the log names it.</summary>
    internal LambdaExpression? Bound { get; init; }

    /// <summary>What the call site says of the control in <c>aria-*</c>, <c>data-*</c> and any other attribute: on what has its id, as on a plain one.</summary>
    internal IReadOnlyDictionary<string, string?>? Names { get; init; }

    internal IReadOnlyDictionary<string, string?>? Marks { get; init; }

    internal IReadOnlyDictionary<string, string?>? Attributes { get; init; }

    /// <summary>The name its answers are posted under by a plain HTML form; null for none.</summary>
    internal string? Posts { get; init; }

    /// <summary>Classes for what opens the list.</summary>
    internal string? Look { get; init; }
}
