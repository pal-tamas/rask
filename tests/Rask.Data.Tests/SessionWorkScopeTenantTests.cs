#pragma warning disable RASK014 // the live session under test is handed its root component itself
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Live;

namespace Rask.Data.Tests;

/// <summary>
///     Every piece of work a session does — an event, a render, a query's fetch, each entered through its work scope — is
///     done as the session: a tenant scope the flow carried in from a job or a handler is set aside while it runs, and a
///     scope the work opens inside still wins.
/// </summary>
public sealed class SessionWorkScopeTenantTests
{
    private static readonly Guid Claessens = Guid.NewGuid();
    private static readonly Guid Hunland = Guid.NewGuid();

    [Fact]
    public void Work_entered_from_a_flow_across_tenants_is_done_in_the_sessions_tenant()
    {
        using var session = InTenant(Claessens);
        using var across = TenantInFlight.Across();

        Guid? key;
        bool acrossInside;
        using (session.EnterWorkScope())
        {
            key = TenantInFlight.Key;
            acrossInside = TenantInFlight.IsAcrossTenants;
        }

        Assert.Equal(Claessens, key);
        Assert.False(acrossInside);
        Assert.True(TenantInFlight.IsAcrossTenants);
    }

    [Fact]
    public void Work_entered_from_another_tenants_flow_is_done_in_the_sessions_tenant()
    {
        using var session = InTenant(Claessens);
        using var job = TenantInFlight.Use(Hunland);

        Guid? key;
        using (session.EnterWorkScope())
        {
            key = TenantInFlight.Key;
        }

        Assert.Equal(Claessens, key);
        Assert.Equal(Hunland, TenantInFlight.Key);
    }

    [Fact]
    public void A_session_that_began_with_no_explicit_tenant_does_its_work_with_none()
    {
        using var session = new WorkSession();
        using var job = TenantInFlight.Use(Hunland);

        Guid? explicitInside;
        bool acrossInside;
        using (session.EnterWorkScope())
        {
            explicitInside = TenantInFlight.Explicit;
            acrossInside = TenantInFlight.IsAcrossTenants;
        }

        Assert.Null(explicitInside);
        Assert.False(acrossInside);
    }

    [Fact]
    public void A_scope_the_work_opens_inside_wins_while_it_is_open()
    {
        using var session = InTenant(Claessens);

        bool acrossInside;
        Guid? keyAfter;
        using (session.EnterWorkScope())
        {
            using (TenantInFlight.Across())
            {
                acrossInside = TenantInFlight.IsAcrossTenants;
            }

            keyAfter = TenantInFlight.Key;
        }

        Assert.True(acrossInside);
        Assert.Equal(Claessens, keyAfter);
    }

    [Fact]
    public void Nested_work_scopes_each_restore_what_they_replaced()
    {
        using var session = InTenant(Claessens);
        using var job = TenantInFlight.Use(Hunland);

        Guid? inner;
        Guid? between;
        using (session.EnterWorkScope())
        {
            using (session.EnterWorkScope())
            {
                inner = TenantInFlight.Key;
            }

            between = TenantInFlight.Key;
        }

        Assert.Equal(Claessens, inner);
        Assert.Equal(Claessens, between);
        Assert.Equal(Hunland, TenantInFlight.Key);
    }

    private static WorkSession InTenant(Guid tenant)
    {
        using (TenantInFlight.Use(tenant))
        {
            return new WorkSession();
        }
    }

    // A live session that does nothing but hand out its work scope.
    private sealed class WorkSession() : LiveSessionBase(new EmptyPage(), new ServiceCollection().BuildServiceProvider(), LiveDiffMode.Auto)
    {
        protected override Task RequestRenderInternalAsync(bool publishOnly) => Task.CompletedTask;

        protected override Task RenderInScopeCoreAsync() => Task.CompletedTask;

        protected override ValueTask SendFrameAsync(ReadOnlyMemory<byte> frame) => default;

        // Nothing to tear down: no pooled buffer was ever rented.
        protected override void Dispose(bool disposing)
        {
        }
    }

    private sealed class EmptyPage : Component
    {
        protected override Component? Render() => null;
    }
}
