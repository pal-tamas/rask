using Rask.Core.Querying;

namespace Rask.Old;

/// <summary>
///     The load state of a table whose page fills its rows itself (<see cref="UiTable.Loading" />), read as a query's
///     is: it has no rows to keep on screen meanwhile.
/// </summary>
internal sealed class UiTableLoad : IQueryLoad
{
    /// <inheritdoc />
    public bool IsLoading { get; set; }

    /// <inheritdoc />
    public bool IsPlaceholder => false;
}
