namespace Rask.Values;

/// <summary>
///     One value of a fixed set declared in code — a <see cref="Code" /> or a <see cref="Code{TValue}" /> — seen without
///     its type: what a picker, a column and a wire ask of it.
/// </summary>
public interface ICode
{
    /// <summary>The value a column stores and a wire carries: the id of a <see cref="Code" />, the value of a <see cref="Code{TValue}" />.</summary>
    object Value { get; }

    /// <summary>What it is written as: <c>"HUF"</c>.</summary>
    string Code { get; }

    /// <summary>What a person is shown: its <c>[Display(Name = …)]</c>, else <see cref="Code" />.</summary>
    string Name { get; }

    /// <summary>Whether it is declared <c>[Retired]</c>: still read and shown, never offered, never newly written.</summary>
    bool IsRetired { get; }

    /// <summary>
    ///     Whether the code declares it. False for a value a column or a wire held that no static of the code is — one
    ///     deleted from the code, or written by another program: read, never offered, never newly written.
    /// </summary>
    bool IsKnown { get; }
}
