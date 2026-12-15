using System.Diagnostics.CodeAnalysis;

namespace Rask.Values;

/// <summary>
///     One <see cref="Code" /> or <see cref="Code{TValue}" /> type, asked by its <see cref="Type" />: what a column, a
///     picker and a bound field need of it. Each code's generated <see cref="CodeSet{TCode, TValue}" /> is one.
/// </summary>
internal interface ICodeKind
{
    /// <summary>The code.</summary>
    Type Type { get; }

    /// <summary>What it is stored as.</summary>
    Type Stored { get; }

    /// <summary>Every value not retired, in the order a picker offers them.</summary>
    IReadOnlyList<ICode> All { get; }

    /// <summary>Every value, the retired ones too.</summary>
    IReadOnlyList<ICode> Every { get; }

    /// <summary>The longest stored value of a code stored as text, which its column holds; null for a number.</summary>
    int? LongestText { get; }

    /// <summary>Whether it is a <see cref="Code" />: an id, kept in the column a reference of the same name has.</summary>
    bool IsId { get; }

    /// <summary>The value <paramref name="stored" /> names, known or not.</summary>
    /// <param name="stored">What a column held, of <see cref="Stored" />.</param>
    /// <returns>The value.</returns>
    ICode Read(object stored);

    /// <summary>The value <paramref name="raw" /> — its stored value as text, as a form posts it — names, known or not.</summary>
    /// <param name="raw">The text.</param>
    /// <param name="code">The value, when the text is one of <see cref="Stored" />.</param>
    /// <returns>Whether it is.</returns>
    bool TryParse(string raw, [NotNullWhen(true)] out ICode? code);
}
