using Rask.Core.Querying;

namespace Rask.Old;

/// <summary>
///     A table drawn from its rows' query and the queries it also waits for (<c>Ui.Table.Of(rows, columns)</c>): loading
///     while any of them is, and showing what the rows' query holds.
/// </summary>
internal sealed class UiTableQueries(IQueryLoad rows, params IQueryLoad[] others) : IQueryLoad
{
    /// <summary>The query the rows come from, which a count of rows shown is kept against.</summary>
    internal IQueryLoad Rows => rows;

    /// <inheritdoc />
    public bool IsLoading => rows.IsLoading || Array.Exists(others, other => other.IsLoading);

    /// <inheritdoc />
    public bool IsPlaceholder => rows.IsPlaceholder;
}
