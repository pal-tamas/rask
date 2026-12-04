namespace Rask.Core.Querying;

/// <summary>What a table drawn from a query reads off it, whatever the query's type.</summary>
internal interface IQueryState
{
    bool IsLoading { get; }

    bool IsPlaceholderData { get; }
}
