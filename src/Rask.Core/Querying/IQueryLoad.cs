namespace Rask.Core.Querying;

/// <summary>What a table drawn from a query reads off it, whatever the query's type.</summary>
internal interface IQueryLoad
{
    /// <summary>Nothing to show yet, and nothing has failed.</summary>
    bool IsLoading { get; }

    /// <summary>What it shows stands in for the rows on their way.</summary>
    bool IsPlaceholder { get; }
}
