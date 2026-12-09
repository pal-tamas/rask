namespace Rask.Values;

/// <summary>A <see cref="Unique{T}" /> of any value, read without its type: what Rask's model, query and JSON code reach through.</summary>
internal interface IUnique
{
    /// <summary>The value it wraps.</summary>
    object Value { get; }
}
