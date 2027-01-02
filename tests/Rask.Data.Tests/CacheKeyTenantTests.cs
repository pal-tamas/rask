#pragma warning disable RASK014 // the key is asked of a fragment built here, with no render to name it in
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Core.Caching;
using Rask.Core.Components;
using Rask.Core.Querying;

namespace Rask.Data.Tests;

/// <summary>
///     The keys of what Rask keeps across sessions carry the tenant the data layer reads in: a cached fragment's — also for
///     a visitor whose principal names no tenant, as a resolver's host-per-tenant visitor's does not — and a shared query's,
///     which is never shared at all when what it reads hides members from some users.
/// </summary>
public sealed class CacheKeyTenantTests
{
    private static readonly Guid Acme = Guid.NewGuid();
    private static readonly Guid Globex = Guid.NewGuid();

    [Fact]
    public void Two_tenants_of_one_anonymous_visitor_never_share_a_cached_fragment()
    {
        using var services = Anonymous();
        var fragment = new Cached { Name = "board" };

        string? acme;
        string? globex;
        using (TenantInFlight.Use(Acme))
        {
            acme = FragmentKeys.For(fragment, services);
        }

        using (TenantInFlight.Use(Globex))
        {
            globex = FragmentKeys.For(fragment, services);
        }

        Assert.NotNull(acme);
        Assert.NotNull(globex);
        Assert.NotEqual(acme, globex);
    }

    [Fact]
    public void One_tenant_keys_a_cached_fragment_the_same_every_time()
    {
        using var services = Anonymous();
        var fragment = new Cached { Name = "board" };
        using var inAcme = TenantInFlight.Use(Acme);

        var first = FragmentKeys.For(fragment, services);
        var second = FragmentKeys.For(fragment, services);

        Assert.Equal(first, second);
    }

    [Fact]
    public void Two_tenants_never_share_a_query_result()
    {
        Type[] reads = [typeof(CacheKeyTenantTests)];

        SharedKey? acme;
        SharedKey? globex;
        using (TenantInFlight.Use(Acme))
        {
            acme = SharedQueries.KeyNow(reads);
        }

        using (TenantInFlight.Use(Globex))
        {
            globex = SharedQueries.KeyNow(reads);
        }

        Assert.NotEqual(acme, globex);
        Assert.Equal(Acme, acme?.Tenant);
        Assert.Equal(Globex, globex?.Tenant);
    }

    [Fact]
    public void A_query_of_a_type_with_a_gated_member_is_never_shared()
    {
        GeneratedGates.Declare(typeof(GatedPayroll), "Salary", new object());
        using var inAcme = TenantInFlight.Use(Acme);

        var key = SharedQueries.KeyNow([typeof(GatedPayroll)]);

        Assert.Null(key);
    }

    private static ServiceProvider Anonymous() =>
        new ServiceCollection().AddSingleton<IUserProvider>(new Visitor(new ClaimsPrincipal(new ClaimsIdentity()))).BuildServiceProvider();

    // A type whose Salary a gate hides from some users: only its name is read.
    private static class GatedPayroll
    {
    }

    private sealed class Visitor(ClaimsPrincipal principal) : IUserProvider
    {
        public ClaimsPrincipal Current { get; } = principal;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }
}
