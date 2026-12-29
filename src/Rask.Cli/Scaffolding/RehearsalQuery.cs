namespace Rask.Cli.Scaffolding;

/// <summary><c>"query"</c>: one GET through the app, authenticated with a key minted in the copy.</summary>
internal sealed class RehearsalQuery
{
    /// <summary>The path, with <c>{result}</c> (the SQL's answer), <c>{from}</c> (31 days ago) and <c>{to}</c> (tomorrow).</summary>
    public string? Path { get; set; }

    /// <summary>The SQL file run in the copy first, from the repository's root.</summary>
    public string? Sql { get; set; }

    /// <summary><c>key</c> (the SQL stores <c>$(TokenHash)</c>, sha256 of the bearer), <c>jwt</c> (the SQL answers the claims) or <c>none</c>.</summary>
    public string? Token { get; set; }

    /// <summary>What a <c>key</c> bearer starts with (<c>tracker_</c>).</summary>
    public string? KeyPrefix { get; set; }

    /// <summary>The statuses that pass (default 200).</summary>
    public IReadOnlyList<int>? Expect { get; set; }
}
