#pragma warning disable RASK014 // the live session under test is handed its root component itself
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Live;

namespace Rask.Data.Tests;

/// <summary>
///     A repaint made while a handler awaits inside a tenant scope of its own — <c>Tenant.Across()</c>,
///     <c>Tenant.None()</c> — is drawn in the tenant the handler was dispatched in. Inherited from the continuation
///     that asked for it, the page rendered with no tenant and showed its "no tenant" branch for one frame on every
///     click, though the handler's own reads were right and the log was clean.
/// </summary>
public sealed class HandlerRepaintTenantTests
{
    private static readonly Guid Acme = Guid.NewGuid();

    private static JsonElement NoPayload => JsonDocument.Parse("{}").RootElement;

    [Fact]
    public async Task A_handlers_repaint_while_it_reads_across_tenants_is_drawn_in_the_tenant_it_was_dispatched_in()
    {
        using var session = new TenantSession();
        var page = session.Page;
        using var dispatchedIn = TenantInFlight.Use(Acme);
        page.On(async () =>
        {
            using (TenantInFlight.Across())
            {
                await session.ReadLeavingTheHandlersContext();
            }
        });

        await page.Press();

        Assert.Equal<Guid?>([Acme, Acme, Acme], session.Repainted);
    }

    [Fact]
    public async Task A_handlers_repaint_while_it_has_cleared_the_tenant_is_drawn_in_the_tenant_it_was_dispatched_in()
    {
        using var session = new TenantSession();
        var page = session.Page;
        using var dispatchedIn = TenantInFlight.Use(Acme);
        page.On(async () =>
        {
            using (TenantInFlight.None())
            {
                await session.ReadLeavingTheHandlersContext();
            }
        });

        await page.Press();

        Assert.Equal<Guid?>([Acme, Acme, Acme], session.Repainted);
    }

    [Fact]
    public async Task The_handler_itself_keeps_the_scope_it_opened_while_its_repaints_leave_it()
    {
        using var session = new TenantSession();
        var page = session.Page;
        using var dispatchedIn = TenantInFlight.Use(Acme);
        var acrossAfterTheAwait = false;
        page.On(async () =>
        {
            using (TenantInFlight.Across())
            {
                await session.ReadLeavingTheHandlersContext();
                acrossAfterTheAwait = TenantInFlight.IsAcrossTenants;
            }
        });

        await page.Press();

        Assert.True(acrossAfterTheAwait);
        Assert.All(session.Repainted, tenant => Assert.Equal(Acme, tenant));
    }

    // A live session whose repaint records the tenant it was drawn in, and nothing else. No budget: every
    // continuation of a handler is repainted — the handler's own repaint as it awaits (the budget's), then the read's
    // continuation's before and after it runs: three, each in the tenant the handler was dispatched in.
    private sealed class TenantSession() : LiveSessionBase(new TenantPage(), new ServiceCollection().BuildServiceProvider(), LiveDiffMode.Auto)
    {
        private readonly List<Guid?> _repainted = [];

        // Answered by the first repaint, which is made only once the handler is waiting on the read.
        private readonly TaskCompletionSource _readAnswered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TenantPage Page => (TenantPage)View;

        public IReadOnlyList<Guid?> Repainted
        {
            get
            {
                lock (_repainted)
                {
                    return [.. _repainted];
                }
            }
        }

        // As a data layer's read does: it leaves the handler's context, so it comes back in the handler's scope on the
        // pool, and the handler's continuation is posted from there. Answered by the handler's first repaint, never by
        // the clock: a read answered before the handler awaited it would finish the handler in line and leave no
        // repaint of the read's continuation to look at — which a delay did whenever the runner stalled the handler's
        // thread past it.
        public async Task ReadLeavingTheHandlersContext() => await _readAnswered.Task.ConfigureAwait(false);

        protected override Task RequestRenderInternalAsync(bool publishOnly) => Task.CompletedTask;

        protected override Task RenderInScopeCoreAsync()
        {
            lock (_repainted)
            {
                _repainted.Add(TenantInFlight.Key);
            }

            _readAnswered.TrySetResult();
            return Task.CompletedTask;
        }

        protected override ValueTask SendFrameAsync(ReadOnlyMemory<byte> frame) => default;

        // Nothing to tear down: no pooled buffer was ever rented.
        protected override void Dispose(bool disposing)
        {
        }
    }

    private sealed class TenantPage : Component
    {
        private string? _handler;

        public void On(Func<Task> handler) => _handler = RegisterHandler(handler);

        public async Task Press() => Assert.True(await TryInvokeHandlerAsync(_handler!, NoPayload));

        protected override Component? Render() => null;
    }
}
