using System.Collections;
using System.ComponentModel;

namespace Rask.Core.Forms;

/// <summary>A request's own list of rows, as <see cref="IRequestRows{TRow}" />. Written by generated code only.</summary>
/// <typeparam name="TRow">The request's row.</typeparam>
/// <typeparam name="TShared">What the row has in common with the other request's.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class RequestRows<TRow, TShared> : IRequestRows<TShared>, IEquatable<RequestRows<TRow, TShared>>
    where TRow : class, TShared, new()
{
    private readonly IList<TRow> _rows;

    /// <summary>Over <paramref name="rows" />, which every change is made to.</summary>
    /// <param name="rows">The request's list.</param>
    public RequestRows(IList<TRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        _rows = rows;
    }

    /// <inheritdoc />
    public int Count => _rows.Count;

    /// <inheritdoc />
    public TShared this[int index] => _rows[index];

    /// <inheritdoc />
    public TShared Add()
    {
        var row = new TRow();
        _rows.Add(row);
        return row;
    }

    /// <inheritdoc />
    public bool Remove(TShared row) => row is TRow own && _rows.Remove(own);

    /// <inheritdoc />
    public IEnumerator<TShared> GetEnumerator()
    {
        foreach (var row in _rows)
        {
            yield return row;
        }
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Whether both stand for one list: the form asks for it anew at each draw.</summary>
    /// <param name="other">Another.</param>
    public bool Equals(RequestRows<TRow, TShared>? other) => other is not null && ReferenceEquals(_rows, other._rows);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as RequestRows<TRow, TShared>);

    /// <inheritdoc />
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_rows);
}
