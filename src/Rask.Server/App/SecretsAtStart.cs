using Microsoft.Extensions.Hosting;
using Rask.Data;

namespace Rask;

/// <summary>
///     Hands the host's <see cref="ISecrets" /> and <see cref="IPasswordHashes" /> to what runs outside any work — a
///     seeder at start, a migration's data step — so a <c>Secret</c> column written there is encrypted with the same keys,
///     and a <c>Password</c> column hashed the same way, as one written by a page. A host's own hosted services start in
///     the flow this marks, so another host started in the process since never lends them its keys.
/// </summary>
internal sealed class SecretsAtStart(ISecrets secrets, IPasswordHashes passwords) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // This host's, for its own hosted services; and the process's, for what no host's flow runs, when no host's was
        // set before.
        SecretKeeping.StartHost(secrets);
        PasswordKeeping.StartHost(passwords);
        SecretKeeping.Default ??= secrets;
        PasswordKeeping.Default ??= passwords;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (ReferenceEquals(SecretKeeping.Default, secrets))
        {
            SecretKeeping.Default = null;
        }

        if (ReferenceEquals(PasswordKeeping.Default, passwords))
        {
            PasswordKeeping.Default = null;
        }

        return Task.CompletedTask;
    }
}
