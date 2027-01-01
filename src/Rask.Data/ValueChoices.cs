using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using Rask.Core.Querying;

namespace Rask.Data;

/// <summary>The values rows hold as a picker's rows: read whole, each once, then named, searched and ordered here, in the reader's language.</summary>
/// <remarks>A column a filter offers the values of holds few: countries, currencies, states. The names are the app's, which no database can search.</remarks>
/// <typeparam name="TValue">The values.</typeparam>
/// <param name="asked">The projection that reads them, for what it asks.</param>
/// <param name="read">Reads them.</param>
internal sealed class ValueChoices<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] TValue>(
    IAskedQuery asked, Func<CancellationToken, Task<List<TValue>>> read) : IChoiceSource<TValue>, IReadsTables
{
    private const CompareOptions Loosely = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    /// <inheritdoc />
    public object? Question { get; } = (QueryQuestion.Of(asked.Asked), RaskCulture.Current.Name);

    /// <inheritdoc />
    IReadOnlyList<Type> IReadsTables.Tables => TablesRead.Of(asked.Asked);

    /// <inheritdoc />
    public async Task<ChoiceRowPage<TValue>> Page(
        string typed, int skip, int take, IReadOnlyCollection<TValue>? picked = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(typed);
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfNegative(take);
        var (words, compare, order) = (typed.Trim(), RaskCulture.Current.CompareInfo, TextOrder.Current);

        var found = (await read(cancellationToken).ConfigureAwait(false)).Distinct().Select(Row)
            .Where(row => words.Length == 0 || Holds(row.Text) || (row.Detail is { } detail && Holds(detail)))
            .OrderBy(static row => row.Text, order)
            .ToList();
        return new ChoiceRowPage<TValue>([.. found.Skip(skip).Take(take)], found.Count, [.. (picked ?? []).Distinct().Select(Row)]);

        bool Holds(string said) => compare.IndexOf(said, words, Loosely) >= 0;
    }

    /// <inheritdoc />
    public Task<ChoiceRow<TValue>?> Find(TValue id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        return Task.FromResult<ChoiceRow<TValue>?>(Row(id));
    }

    // As a select over a member of that type shows it; a currency with its code beside its name, which is what most look for.
    private static ChoiceRow<TValue> Row(TValue value) => new(value, Named(value), value is Currency { Code: var code } ? code : null);

    private static string Named(TValue value) => value switch
    {
        string text => text,
        Country country => country.DisplayName(),
        Currency currency => currency.DisplayName(),
        Enum when EnumOptions.Of(typeof(TValue)).FirstOrDefault(offered => Equals(offered.Value, value)) is { } option => option.Label,
        ICode code => code.Name,
        IFormattable written => written.ToString(null, RaskCulture.Current),
        _ => value?.ToString() ?? "",
    };
}
