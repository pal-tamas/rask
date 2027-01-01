using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Rask.Core.Diagnostics;

namespace Rask.Data;

/// <summary>Whether the database can order by what a projection puts in a member of its row, asked once for each, without running anything.</summary>
internal static class OrderableKeys
{
    // By the projection as written, so there are as many as the app has lists and columns.
    private static readonly ConcurrentDictionary<(string? Provider, string Selector, string Member), bool> Known = new();

    /// <summary>Whether <paramref name="ordered" /> can be read as it is ordered; the log says it once when not.</summary>
    /// <param name="ordered">The rows, ordered by it.</param>
    /// <param name="context">The database they are read from.</param>
    /// <param name="selector">The projection.</param>
    /// <param name="row">What it makes of a row.</param>
    /// <param name="member">The member of <paramref name="row" />.</param>
    internal static bool Take<T>(IQueryable<T> ordered, DbContext context, string selector, Type row, string member) =>
        Known.GetOrAdd((context.Database.ProviderName, selector, member), _ => Translates(ordered, context, row, member));

    private static bool Translates<T>(IQueryable<T> ordered, DbContext context, Type row, string member)
    {
        try
        {
            _ = ModelQueryBinder.BindNested(ordered, context).ToQueryString();
            return true;
        }
        catch (InvalidOperationException unordered)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Warning,
                "Rask.Data",
                $"{typeof(T).Name}: the database cannot order the rows by what the projection puts in {row.Name}.{member}, so the list keeps its own order.",
                unordered);
            return false;
        }
    }
}
