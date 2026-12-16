#pragma warning disable RASK014 // the live session under test is handed its root component itself
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Live;

namespace Rask.Data.Tests;

/// <summary>
///     A render a session is asked for from another flow — a save's notice outdating its queries, made in a job's
///     <c>Tenant.Use(other)</c> or <c>Tenant.Across()</c> and as the job's user — is drawn as the session, never as the
///     flow that asked. Inherited, a page of one tenant read another tenant's rows, or every tenant's (TA, 2026-12-15).
/// </summary>
public sealed class SessionRenderTenantTests
{
    private static readonly Guid Claessens = Guid.NewGuid();
    private static readonly Guid Hunland = Guid.NewGuid();
    private static readonly Guid JobUser = Guid.NewGuid();

    [Fact]
    public async Task A_render_asked_for_from_a_job_in_another_tenant_is_drawn_in_the_sessions_tenant()
    {
        using var session = InTenant(Claessens);

        using (TenantInFlight.Use(Hunland))
        using (Current.UseUser(JobUser))
        {
            session.Page.StateHasChanged();
            await session.Rendered.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        }

        var drawn = Assert.Single(session.Renders);
        Assert.Equal(Claessens, drawn.Tenant);
        Assert.False(drawn.Across);
        Assert.NotEqual(JobUser, drawn.User);
    }

    [Fact]
    public async Task A_render_asked_for_from_a_job_across_tenants_is_drawn_in_the_sessions_tenant()
    {
        using var session = InTenant(Claessens);

        using (TenantInFlight.Across())
        {
            await session.RequestRender();
        }

        var drawn = Assert.Single(session.Renders);
        Assert.Equal(Claessens, drawn.Tenant);
        Assert.False(drawn.Across);
    }

    [Fact]
    public async Task A_session_that_began_with_no_explicit_tenant_renders_with_none_whatever_scope_asks()
    {
        // As in an app: the session's principal says the tenant, so no explicit scope may stand over it.
        using var session = new RecordingSession();

        using (TenantInFlight.Use(Hunland))
        {
            await session.RequestPublishRender();
        }

        using (TenantInFlight.Across())
        {
            await session.RequestRender();
        }

        Assert.Equal(2, session.Renders.Count);
        Assert.All(session.Renders, drawn =>
        {
            Assert.Null(drawn.Explicit);
            Assert.False(drawn.Across);
        });
    }

    [Fact]
    public async Task A_render_asked_for_under_another_principal_is_drawn_as_the_sessions()
    {
        var bob = new ClaimsPrincipal(new ClaimsIdentity([new Claim(TenantInFlight.ClaimType, Claessens.ToString())], "Test"));
        var job = new ClaimsPrincipal(new ClaimsIdentity([new Claim(TenantInFlight.ClaimType, Hunland.ToString())], "Test"));
        RecordingSession session;
        using (Current.UsePrincipal(bob))
        {
            session = new RecordingSession();
        }

        using (session)
        {
            using (Current.UsePrincipal(job))
            {
                await session.RequestRender();
            }

            Assert.Equal(Claessens, Assert.Single(session.Renders).Tenant);
        }
    }

    [Fact]
    public async Task The_asker_keeps_its_own_scope_after_asking()
    {
        using var session = InTenant(Claessens);

        using (TenantInFlight.Use(Hunland))
        {
            await session.RequestRender();
            Assert.Equal(Hunland, TenantInFlight.Key);
        }

        using (TenantInFlight.Across())
        {
            await session.RequestRender();
            Assert.True(TenantInFlight.IsAcrossTenants);
        }
    }

    private static RecordingSession InTenant(Guid tenant)
    {
        using (TenantInFlight.Use(tenant))
        {
            return new RecordingSession();
        }
    }

    private sealed record Drawn(Guid? Tenant, Guid? Explicit, bool Across, Guid? User);

    // A live session whose render records who it was drawn for, and nothing else.
    private sealed class RecordingSession() : LiveSessionBase(new EmptyPage(), new ServiceCollection().BuildServiceProvider(), LiveDiffMode.Auto)
    {
        private readonly List<Drawn> _renders = [];
        private TaskCompletionSource _rendered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public EmptyPage Page => (EmptyPage)View;

        public Task Rendered => _rendered.Task;

        public IReadOnlyList<Drawn> Renders
        {
            get
            {
                lock (_renders)
                {
                    return [.. _renders];
                }
            }
        }

        protected override async Task RequestRenderInternalAsync(bool publishOnly)
        {
            // Past an await, as a real render is: what it reads there is the flow it was started in.
            await Task.Yield();
            lock (_renders)
            {
                _renders.Add(new Drawn(TenantInFlight.Key, TenantInFlight.Explicit, TenantInFlight.IsAcrossTenants, CurrentUser.Id));
            }

            _rendered.TrySetResult();
        }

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
