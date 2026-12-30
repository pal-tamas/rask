namespace Rask.Old;

/// <summary>
///     The words of the rows a select or a pillbox offers, by their values: <c>companies.Name(filter.CompanyId)</c> for
///     a page's heading, <c>vehicles.Names(filter.VehicleIds)</c> for a filter's badge.
/// </summary>
/// <remarks>
///     The same <see cref="Ui.Choice{T}" /> rows <c>.Choices(…)</c> is handed, so a page names what it picked the way the
///     list did, without a lookup of its own. Values are compared with <see cref="EqualityComparer{T}.Default" />.
/// </remarks>
public static class UiChoiceNames
{
    /// <summary>The words shown for an id no row holds: the row was removed, or is another tenant's.</summary>
    private const string Unknown = "?";

    extension<T>(IEnumerable<Ui.Choice<T>> choices)
        where T : struct
    {
        /// <summary>The words of the row that holds <paramref name="id" />.</summary>
        /// <param name="id">The value picked: none for nothing picked.</param>
        /// <returns>The row's words; null for no id, or an id no row holds.</returns>
        public string? Name(T? id) => id is { } held ? Find(choices, held) : null;
    }

    extension<T>(IEnumerable<Ui.Choice<T>> choices)
        where T : class
    {
        /// <summary>The words of the row that holds <paramref name="id" />.</summary>
        /// <param name="id">The value picked: null for nothing picked.</param>
        /// <returns>The row's words; null for no id, or an id no row holds.</returns>
        public string? Name(T? id) => id is null ? null : Find(choices, id);
    }

    extension<T>(IEnumerable<Ui.Choice<T>> choices)
    {
        /// <summary>
        ///     The words of the rows that hold <paramref name="ids" />, in the order of the ids — what
        ///     <c>Ui.Filter.Shown(…)</c> lists — with "?" for an id no row holds, so a count never hides one.
        /// </summary>
        /// <param name="ids">The values picked: null or none for nothing picked.</param>
        /// <returns>One name an id; empty for none.</returns>
        public IReadOnlyList<string> Names(IEnumerable<T>? ids)
        {
            ArgumentNullException.ThrowIfNull(choices);
            if (ids is null)
            {
                return [];
            }

            // Looked up once a row, not once an id: a lookup, as a dictionary cannot be keyed by a T that may be null.
            var named = choices.ToLookup(choice => choice.Value, choice => choice.Name);
            return [.. ids.Select(id => named[id].FirstOrDefault() ?? Unknown)];
        }
    }

    private static string? Find<T>(IEnumerable<Ui.Choice<T>> choices, T id)
    {
        ArgumentNullException.ThrowIfNull(choices);
        var comparer = EqualityComparer<T>.Default;
        return choices.Where(choice => comparer.Equals(choice.Value, id)).Select(choice => choice.Name).FirstOrDefault();
    }
}
