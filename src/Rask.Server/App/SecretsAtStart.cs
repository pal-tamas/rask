using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Hosting;
using Rask.Data;

namespace Rask;

/// <summary>
///     Hands the host's Data Protection key ring to what runs outside any work — a seeder at start, a job's first read — so
///     a <c>Secret</c> column written there is encrypted with the same keys as one written by a page.
/// </summary>
internal sealed class SecretsAtStart(IDataProtectionProvider keys) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        SecretKeeping.Default ??= keys;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (ReferenceEquals(SecretKeeping.Default, keys))
        {
            SecretKeeping.Default = null;
        }

        return Task.CompletedTask;
    }
}
