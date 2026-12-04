using static Rask.Cli.Commands.DockerCommands;

namespace Rask.Cli.Commands;

/// <summary>
/// The domain path's swap, once the box is read and checked: the new image's migrations planned, the running colour
/// held when one must run alone, the migrations run as their own step, the next colour started and gated, the proxy
/// pointed at it. The old colour is never removed here — the caller retires it once traffic is on the new one.
/// </summary>
internal sealed partial class DeployCommand
{
    /// <summary>Everything one swap needs: where, what to start, and what it must pass.</summary>
    private sealed record ColourSwap(
        string Host, string Slug, string Domain, string? Current, string NewColor, IReadOnlyList<string> Env, string Tag,
        ServingCheck Serving, string Redirects, ProxyPlan Proxy)
    {
        public string NewContainer => $"{Slug}-{NewColor}";

        public string? Running => string.IsNullOrEmpty(Current) ? null : $"{Slug}-{Current}";
    }

    /// <summary>Whether traffic is on the new colour, and the old colour held for an exclusive migration (dropped by the caller once it is).</summary>
    private async Task<(bool Routed, HeldContainer? Held)> SwapColoursAsync(ColourSwap swap, CancellationToken cancellationToken)
    {
        var (host, slug, domain, env, tag) = (swap.Host, swap.Slug, swap.Domain, swap.Env, swap.Tag);

        // What the new image would migrate is asked before anything of the running colour stops — on a first deploy too,
        // whose app only checks its database as it starts, so the migrate step is what makes it. A rollback's image is the
        // one that served before.
        var asks = string.Equals(tag, CurrentTag, StringComparison.Ordinal);
        if (await PlanMigrationsAsync(host, slug, domain, env, tag, asks, cancellationToken).ConfigureAwait(false) is not { } pending)
        {
            return (false, null);
        }

        var (holding, held) = await HoldForExclusiveAsync(swap, pending, cancellationToken).ConfigureAwait(false);

        // The migrations as their own step, before the app starts — so the health check below never waits on one.
        if (!holding || !await MigrateFirstAsync(host, slug, domain, env, tag, pending, held, swap.Serving, cancellationToken).ConfigureAwait(false))
        {
            return (false, held);
        }

        if (await StartAndGateAsync(host, slug, domain, swap.NewColor, env, tag, swap.Serving, swap.Redirects, cancellationToken).ConfigureAwait(false) is { } failure)
        {
            await SayColourFailedAsync(swap, held, pending, failure, cancellationToken).ConfigureAwait(false);
            return (false, held);
        }

        var change = new ProxySwitch(host, slug, domain, new RouteTarget(swap.NewContainer, swap.Serving.ContainerPort, swap.Redirects), swap.Proxy, swap.Serving.HealthEnabled, swap.Serving.HealthPath);
        if (await RouteNewColorAsync(change, env, keepOnFailure: held is not null, cancellationToken).ConfigureAwait(false))
        {
            return (true, held);
        }

        if (held is not null)
        {
            Console.WriteErrorLine(
                $"{swap.NewContainer} is migrated, running and healthy, but the proxy could not be pointed at it — {slug} is DOWN until it is. Deploy again (nothing is left to migrate); {HeldContainer(slug)} is kept, stopped.",
                ConsoleStyle.Error);
        }

        return (false, held);
    }

    /// <summary>
    /// Stop-then-start for an exclusive migration: the running colour is held (stopped, kept) and any other colour of this
    /// app retired. <c>(true, null)</c> when nothing must run alone; <c>(false, null)</c>, said, when the hold failed.
    /// </summary>
    private async Task<(bool Ok, HeldContainer? Held)> HoldForExclusiveAsync(ColourSwap swap, PendingMigrations pending, CancellationToken cancellationToken)
    {
        if (!pending.HasExclusive || swap.Running is not { } running)
        {
            return (true, null);
        }

        SayStoppingForExclusive(running, pending.Exclusive);
        await RetireOldColorsAsync(swap.Host, swap.Slug, running, cancellationToken).ConfigureAwait(false);
        return await HoldAsync(swap.Host, swap.Slug, running, StopBudget, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The new colour did not come up: the old one serves on — or, held after a committed migration, the way out is said.</summary>
    private async Task SayColourFailedAsync(ColourSwap swap, HeldContainer? held, PendingMigrations pending, string failure, CancellationToken cancellationToken)
    {
        Console.WriteErrorLine(failure, ConsoleStyle.Error);
        if (held is { } kept)
        {
            SayDownAfterMigration(swap.Slug, pending.Exclusive);
            SayRecovery(swap.Host, kept, FailedContainer(swap.Slug), pending.Exclusive, committed: true);
            return;
        }

        await Console.Error.WriteLineAsync(GateFailureAdvice.AsMemory(), cancellationToken).ConfigureAwait(false);
    }
}
