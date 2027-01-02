using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rask.Core.Globalization;

namespace Rask.Values;

/// <summary>
///     The values of one <see cref="Code" /> or <see cref="Code{TValue}" />, as the code generator lists them, and what
///     its generated members ask of them: <c>All</c>, <c>Every</c>, <c>Create</c>, <c>Name</c>. Not an API to write
///     against.
/// </summary>
/// <remarks>
///     The values are read the first time they are asked for, not when the set is made: the set is a static field of
///     the code beside the values it lists, and C# names no order between static fields of two files of one type.
/// </remarks>
/// <typeparam name="TCode">The code.</typeparam>
/// <typeparam name="TValue">What it is stored as.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class CodeSet<TCode, TValue> : ICodeKind
    where TCode : Code<TValue>
    where TValue : notnull
{
    private readonly Lazy<Listed> _listed;
    private readonly Func<TValue, string, TCode> _unknown;

    /// <summary>Lists the values of <typeparamref name="TCode" />. Called by generated code.</summary>
    /// <param name="every">The values, in the order a picker offers them.</param>
    /// <param name="names">Each value's <c>[Display(Name = …)]</c>, or null for one that says none.</param>
    /// <param name="retired">Whether each value is <c>[Retired]</c>.</param>
    /// <param name="unknown">
    ///     Makes a value of the code no static declares — one a column or a wire held — from the value and its text.
    /// </param>
    public CodeSet(Func<TCode[]> every, string?[] names, bool[] retired, Func<TValue, string, TCode> unknown)
    {
        ArgumentNullException.ThrowIfNull(every);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(retired);
        ArgumentNullException.ThrowIfNull(unknown);

        _unknown = unknown;
        _listed = new Lazy<Listed>(() => new Listed(every(), names, retired), LazyThreadSafetyMode.ExecutionAndPublication);
        CodeKinds.Add(typeof(TCode), this);
    }

    /// <summary>Every value not retired, in the order a picker offers them.</summary>
    public IReadOnlyList<TCode> All => _listed.Value.All;

    /// <summary>Every value, the retired ones too, in the order a picker would offer them.</summary>
    public IReadOnlyList<TCode> Every => _listed.Value.Every;

    Type ICodeKind.Type => typeof(TCode);

    Type ICodeKind.Stored => typeof(TValue);

    IReadOnlyList<ICode> ICodeKind.All => All;

    IReadOnlyList<ICode> ICodeKind.Every => Every;

    int? ICodeKind.LongestText => typeof(TValue) == typeof(string)
        ? Every.Select(static code => ((string)(object)code.Value).Length).DefaultIfEmpty(1).Max()
        : null;

    bool ICodeKind.IsId => typeof(Code).IsAssignableFrom(typeof(TCode));

    /// <summary>The value <paramref name="value" /> names: a declared one, or — never refused — one the code does not know.</summary>
    /// <param name="value">What a column or a wire held.</param>
    /// <returns>The value.</returns>
    public TCode Read(TValue value) => _listed.Value.Find(value) ?? Unknown(value);

    /// <summary>
    ///     The declared value <paramref name="value" /> names, retired ones included. Inside a load (a row, an answer a
    ///     browser reads) a value the code does not declare is read as unknown rather than refused.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="field">The field it came from, which the refusal is shown under; or null.</param>
    /// <returns>The value.</returns>
    /// <exception cref="UnprocessableContent">The code declares no such value.</exception>
    public TCode Create(TValue value, string? field = null)
    {
        if (_listed.Value.Find(value) is { } known)
        {
            return known;
        }

        return RowLoading.IsOn
            ? Unknown(value)
            : throw GeneratedValueRules.Refused([new Problem(null, Refusal(value))], field);
    }

    /// <summary>The declared value <paramref name="value" /> names, without an exception.</summary>
    /// <param name="value">The value.</param>
    /// <param name="code">The value, when the code declares it.</param>
    /// <param name="problems">Why it is refused; none when it is not.</param>
    /// <returns>Whether the code declares it.</returns>
    public bool TryCreate(TValue value, [NotNullWhen(true)] out TCode? code, out IReadOnlyList<Problem> problems)
    {
        code = _listed.Value.Find(value);
        problems = code is null ? [new Problem(null, Refusal(value))] : [];
        return code is not null;
    }

    /// <summary>What a field holding <paramref name="value" /> is told: nothing for a declared value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The messages.</returns>
    public IEnumerable<string> Check(TValue value) => _listed.Value.Find(value) is null ? [Refusal(value)] : [];

    /// <summary>What <paramref name="code" /> is shown as: its <c>[Display(Name = …)]</c>, else its code.</summary>
    /// <param name="code">The value.</param>
    /// <returns>Its name.</returns>
    public string NameOf(TCode code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return _listed.Value.IndexOf(code.Value) is { } at && _listed.Value.Names[at] is { } named ? named : code.ToString();
    }

    /// <summary>Whether <paramref name="code" /> is declared <c>[Retired]</c>.</summary>
    /// <param name="code">The value.</param>
    /// <returns>True for a retired one.</returns>
    public bool IsRetired(TCode code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return _listed.Value.IndexOf(code.Value) is { } at && _listed.Value.Retired[at];
    }

    /// <summary>Whether the code declares <paramref name="code" />.</summary>
    /// <param name="code">The value.</param>
    /// <returns>False for a stored value no static is.</returns>
    public bool IsKnown(TCode code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return _listed.Value.IndexOf(code.Value) is not null;
    }

    ICode ICodeKind.Read(object stored) => Read((TValue)stored);

    bool ICodeKind.TryParse(string raw, [NotNullWhen(true)] out ICode? code)
    {
        code = Parsed(raw) is TValue value ? Read(value) : null;
        return code is not null;
    }

    // What a form posted or a route carried: the stored value as text, culture-invariant; null for text that is none.
    private static object? Parsed(string raw)
    {
        var stored = typeof(TValue);
        if (stored == typeof(string))
        {
            return raw;
        }

        if (!long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole))
        {
            return null;
        }

        if (stored == typeof(long))
        {
            return whole;
        }

        if (stored == typeof(int))
        {
            return whole is >= int.MinValue and <= int.MaxValue ? (int)whole : null;
        }

        if (stored == typeof(short))
        {
            return whole is >= short.MinValue and <= short.MaxValue ? (short)whole : null;
        }

        return stored == typeof(byte) && whole is >= byte.MinValue and <= byte.MaxValue ? (byte)whole : null;
    }

    // A value of the code no static declares, called by its value's text.
    private TCode Unknown(TValue value) => _unknown(value, Code<TValue>.Written(value));

    private static string Refusal(TValue value) =>
        RaskStrings.Get(RaskString.ValidationCodeUnknown, "\"{0}\" is not one of the values.", Code<TValue>.Written(value));

    // The values, looked up by what they store, and what each says of itself.
    private sealed class Listed
    {
        private readonly Dictionary<TValue, int> _at;

        public Listed(TCode[] every, string?[] names, bool[] retired)
        {
            if (names.Length != every.Length || retired.Length != every.Length)
            {
                throw new InvalidOperationException(
                    $"{typeof(TCode).Name} lists {every.Length} values, {names.Length} names and {retired.Length} retired flags: generate it again.");
            }

            _at = new Dictionary<TValue, int>(every.Length);
            for (var i = 0; i < every.Length; i++)
            {
                var code = every[i] ?? throw new InvalidOperationException(
                    $"A value of {typeof(TCode).Name} was read before it was made: a static of the code reads All or Every in its own initializer.");
                if (!_at.TryAdd(code.Value, i))
                {
                    throw new InvalidOperationException(
                        $"{typeof(TCode).Name} declares the stored value {Code<TValue>.Written(code.Value)} twice: every value of a code is stored as itself, so each is one of its own.");
                }
            }

            Every = every;
            Names = names;
            Retired = retired;
            All = [.. every.Where((_, i) => !retired[i])];
        }

        public TCode[] Every { get; }

        public TCode[] All { get; }

        public string?[] Names { get; }

        public bool[] Retired { get; }

        public int? IndexOf(TValue value) => _at.TryGetValue(value, out var at) ? at : null;

        public TCode? Find(TValue value) => _at.TryGetValue(value, out var at) ? Every[at] : null;
    }
}
