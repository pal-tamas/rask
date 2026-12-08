namespace Rask.Cli.Scaffolding;

/// <summary><c>"newest"</c>: a table's newest moment, compared before → after.</summary>
internal sealed class RehearsalNewest
{
    /// <summary><c>dbo.Transaction</c>.</summary>
    public string? Table { get; set; }

    /// <summary>The moment's column.</summary>
    public string? Column { get; set; }

    /// <summary>The Windows zone the moments are stored in (<c>Central Europe Standard Time</c>); absent: UTC.</summary>
    public string? TimeZone { get; set; }
}
