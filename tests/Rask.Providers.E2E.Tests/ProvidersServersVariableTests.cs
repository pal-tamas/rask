namespace Rask.Providers.E2E.Tests;

/// <summary>
/// <c>RASK_PROVIDERS_SERVERS</c> names the servers a process may use, and refuses one it does not know: a misspelt name
/// would skip every fact of the server it meant, with nothing red (owner, 2026-12-21).
/// </summary>
public sealed class ProvidersServersVariableTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Unset_it_names_no_server_so_each_may_be_used(string? servers) =>
        Assert.Null(ProviderServer.NamedServers(servers));

    [Theory]
    [InlineData("postgres", new[] { "postgres" })]
    [InlineData("sqlserver", new[] { "sqlserver" })]
    [InlineData("postgres, sqlserver", new[] { "postgres", "sqlserver" })]
    [InlineData("PostgreS", new[] { "PostgreS" })]
    public void Known_servers_are_named_as_given(string servers, string[] named) =>
        Assert.Equal(named, ProviderServer.NamedServers(servers));

    [Theory]
    [InlineData("postgress", "'postgress'")]
    [InlineData("postgres,mysql", "'mysql'")]
    [InlineData("sqlserver,,postgres", "''")]
    public void An_unknown_server_is_refused_by_name(string servers, string named)
    {
        var refused = Assert.Throws<InvalidOperationException>(() => ProviderServer.NamedServers(servers));

        Assert.Contains($"RASK_PROVIDERS_SERVERS={servers} names {named}", refused.Message, StringComparison.Ordinal);
        Assert.Contains("postgres, sqlserver", refused.Message, StringComparison.Ordinal);
    }
}
