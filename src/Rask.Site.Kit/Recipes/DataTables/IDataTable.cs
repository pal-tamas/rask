namespace Rask.Site.Kit;

/// <summary>What the parts around a table ask of it: the columns that can be hidden, and its pages.</summary>
public interface IDataTable
{
    IReadOnlyList<(string Key, string Name, bool Shown)> Columns { get; }

    int Page { get; }

    int Pages { get; }

    int PageSize { get; }

    /// <summary>All the rows, over every page.</summary>
    int Total { get; }

    /// <summary>How many rows are chosen; null where none can be.</summary>
    int? Chosen { get; }

    /// <summary>Whether the reader chooses how many rows a page shows.</summary>
    bool IsSizable { get; }

    void Show(string column, bool shown);

    void Resize(int size);

    /// <summary>The query parameter that keeps the page in the address, so a step is a link; null where the table keeps it.</summary>
    string? PageKey { get; }

    void Turn(int page);
}
