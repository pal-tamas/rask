using Microsoft.Extensions.DependencyInjection;
using Rask.Data;

namespace Rask.Jobs.Tests;

/// <summary>
///     A shared job whose handler asks a policy (<c>[Authorize(Policy = "ops")]</c>) is shown to a colleague only when
///     ASP.NET's authorization admits them — Rask.Core's one evaluation of an <c>[Authorize]</c> rule, the same an
///     aggregate's write asks — and to nobody when no authorization services can decide it: hidden, never shown unchecked.
/// </summary>
public sealed class WorkPolicyTests
{
    private static readonly Guid Alice = Guid.Parse("7a4b6c1e-7b52-4f3c-9d2f-1a1a1a1a1a1b");
    private static readonly Guid Bob = Guid.Parse("8d0f2a77-3c11-4b8e-8e0b-2b2b2b2b2b2c");
    private static readonly Guid Carol = Guid.Parse("9f1e2d77-8a11-4c8e-9e0b-5e5e5e5e5e5f");
    private static readonly Guid Acme = Guid.Parse("aa3f6c55-0d4e-4a7b-b1c2-3c3c3c3c3c3d");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_colleague_the_policy_admits_sees_the_shared_job_and_one_it_refuses_does_not()
    {
        await using var h = Readers.Harness(more: Ops);
        await Enqueue(h, Alice, Acme, new OpsImport("a"), "Nightly ops load");

        var bob = await Readers.Board(h, Bob, Acme);
        var carol = await Readers.Board(h, Carol, Acme, "ops");

        Assert.Empty(bob);
        Assert.Equal("Nightly ops load", Assert.Single(carol).Title);
    }

    [Fact]
    public async Task With_no_authorization_services_to_decide_the_policy_no_colleague_sees_it_but_its_enqueuer_does()
    {
        await using var h = Readers.Harness();
        await Enqueue(h, Alice, Acme, new OpsImport("a"), "Nightly ops load");

        var carol = await Readers.Board(h, Carol, Acme, "ops");
        var alice = await Readers.Board(h, Alice, Acme);

        Assert.Empty(carol);
        Assert.Single(alice); // her own, whatever the policy
    }

    [Fact]
    public async Task A_viewer_the_policy_refuses_has_the_kind_among_those_refused_to_them()
    {
        await using var h = Readers.Harness(more: Ops);

        var bob = await Readers.Viewer(h, Bob, Acme);
        var carol = await Readers.Viewer(h, Carol, Acme, "ops");

        Assert.Contains(bob!.Refused, kind => kind.Contains(nameof(OpsImport), StringComparison.Ordinal));
        Assert.DoesNotContain(carol!.Refused, kind => kind.Contains(nameof(OpsImport), StringComparison.Ordinal));
    }

    // ASP.NET's authorization, with the one policy the kind asks: hold the role ops.
    private static void Ops(IServiceCollection services) =>
        services.AddLogging().AddAuthorizationCore(o => o.AddPolicy("ops", p => p.RequireRole("ops")));

    private static async Task Enqueue(JobsHarness h, Guid user, Guid tenant, IJob job, string title)
    {
        using var who = Current.UseUser(user);
        using var where = TenantInFlight.Use(tenant);
        await h.Queue.Enqueue(job, Ct).Shown(title).ByTenant();
    }
}
