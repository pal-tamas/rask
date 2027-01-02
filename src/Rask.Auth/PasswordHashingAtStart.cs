using Microsoft.Extensions.Hosting;

namespace Rask.Auth;

/// <summary>
/// Hands the host's <see cref="PasswordHasher" /> to what runs outside any work — a seeder at start, a hosted service — so
/// a <see cref="PasswordHash" /> made there is hashed under <see cref="AuthOptions.PasswordHashing" /> like one made by a
/// page.
/// </summary>
internal sealed class PasswordHashingAtStart(PasswordHasher hasher) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // This host's, for its own hosted services; the process's, for what no host's flow runs, when none was set before.
        PasswordHashers.StartHost(hasher);
        PasswordHashers.AtStart ??= hasher;
        Rask.Data.PasswordKeeping.StartHost(AuthPasswordHashes.Instance);
        Rask.Data.PasswordKeeping.Default ??= AuthPasswordHashes.Instance;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (ReferenceEquals(PasswordHashers.AtStart, hasher))
        {
            PasswordHashers.AtStart = null;
        }

        return Task.CompletedTask;
    }
}
