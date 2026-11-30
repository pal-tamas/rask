using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     What a table whose key moves from a store-numbered integer to a client-made <see cref="Guid" /> does with the rows it
///     holds: which column says a row is still waiting, which instant the carried rows' new ids are made from, whether the
///     processed rows are carried too or dropped as history, and which columns a waiting row is carried WITHOUT — its claim,
///     so the first instance on the new key runs it again rather than waiting out a claim no instance holds any more.
/// </summary>
/// <remarks>
///     Carried as an entity-type annotation (<c>RebuildsStoreKey</c>), so the battery that owns the table says it and the
///     differ, which knows nothing of batteries, reads it off the target model. A table without it is never rebuilt.
/// </remarks>
/// <param name="Pending">The property that is null on a row still to be processed, or null when no row ever waits.</param>
/// <param name="KeepBy">The instant a carried row's new id is made from, or null when no row is carried.</param>
/// <param name="History">Whether the processed rows are carried too; when not, only the waiting ones are.</param>
/// <param name="Released">The properties a waiting row is carried without (set null): its claim.</param>
internal sealed record StoreKeyRebuild(string? Pending, string? KeepBy, bool History, IReadOnlyList<string> Released)
{
    /// <summary>The entity-type annotation: <c>"{pending}|{keepBy}|{history}|{released,…}"</c>, any part empty.</summary>
    internal const string Annotation = "Rask:StoreKeyRebuild";

    private const string HistoryWord = "history";

    /// <summary>The annotation's value.</summary>
    internal static string Format(string? pending, string? keepBy, bool history, IReadOnlyList<string> released) =>
        $"{pending}|{keepBy}|{(history ? HistoryWord : "")}|{string.Join(',', released)}";

    /// <summary>
    ///     Whether a waiting row cannot be carried — there is no instant to key it by — so the rebuild must refuse while
    ///     one is there.
    /// </summary>
    internal bool RefusesWaiting => Pending is not null && KeepBy is null;

    /// <summary>What <paramref name="table" />'s entity says of its rows, or null when it says nothing.</summary>
    internal static StoreKeyRebuild? Of(ITable table)
    {
        foreach (var mapping in table.EntityTypeMappings)
        {
            if (mapping.TypeBase.FindAnnotation(Annotation)?.Value is string value)
            {
                return Parse(value);
            }
        }

        return null;
    }

    /// <summary>
    ///     Reads an annotation's value. The two-part form of before (<c>"{pending}|{keepBy}"</c>, still in a model snapshot)
    ///     carries every row when there is a <c>keepBy</c>, and releases nothing.
    /// </summary>
    internal static StoreKeyRebuild Parse(string value)
    {
        var parts = value.Split('|');
        var pending = OrNull(parts[0]);
        var keepBy = parts.Length > 1 ? OrNull(parts[1]) : null;
        var history = parts.Length > 2 ? string.Equals(parts[2], HistoryWord, StringComparison.Ordinal) : keepBy is not null;
        IReadOnlyList<string> released = parts.Length > 3 ? parts[3].Split(',', StringSplitOptions.RemoveEmptyEntries) : [];
        return new StoreKeyRebuild(pending, keepBy, history, released);
    }

    private static string? OrNull(string part) => part.Length == 0 ? null : part;
}
