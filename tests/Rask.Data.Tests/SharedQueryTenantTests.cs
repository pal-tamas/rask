using Rask.Core.Querying;

namespace Rask.Data.Tests;

/// <summary>
///     A query's result is shared under the tenant its reads are filtered by, and under none when there is no single
///     tenant: work outside one, and a deliberate Across.
/// </summary>
public sealed class SharedQueryTenantTests
{
    [Fact]
    public void A_query_shares_under_the_tenant_in_flight()
    {
        var acme = Guid.NewGuid();
        Guid? shared;

        using (TenantInFlight.Use(acme))
        {
            shared = SharedQueries.KeyNow([typeof(SharedQueryTenantTests)])?.Tenant;
        }

        Assert.Equal(acme, shared);
    }

    [Theory]
    [InlineData("no tenant")]
    [InlineData("across")]
    [InlineData("none")]
    public void Work_in_no_single_tenant_shares_nothing(string work)
    {
        using var scope = work switch
        {
            "across" => TenantInFlight.Across(),
            "none" => TenantInFlight.None(),
            _ => null,
        };

        var key = SharedQueries.KeyNow([typeof(SharedQueryTenantTests)]);

        Assert.Null(key);
    }
}
