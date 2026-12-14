using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Data;

namespace Rask.Server.Tests.App;

/// <summary>
///     A server host encrypts a <c>Secret</c> column with its Data Protection key ring, hashes a <c>Password</c> column with
///     Rask.Auth's hasher, and hands both to what runs at start.
/// </summary>
/// <remarks>
///     Runs alone: what a host hands over at start is the process's <c>SecretKeeping.Default</c>, which any host another
///     test starts side by side sets first (<c>??=</c>), so the hand-over read back would be that host's.
/// </remarks>
[Collection(DataProtectionSecretsCollection.Name)]
public sealed class DataProtectionSecretsTests
{
    private static ServiceProvider Host()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        DataHostSeams.Add(services);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void A_server_host_keeps_a_secret_as_a_ciphertext_its_key_ring_reads_back()
    {
        using var host = Host();
        var secrets = host.GetRequiredService<ISecrets>();

        var stored = secrets.Protect("k-123");

        Assert.NotEqual("k-123", stored);
        Assert.DoesNotContain("k-123", stored, StringComparison.Ordinal);
        Assert.Equal("k-123", secrets.Unprotect(stored));
    }

    [Fact]
    public async Task The_host_hands_its_secrets_to_what_runs_outside_any_work_while_it_runs()
    {
        var before = SecretKeeping.Default;
        SecretKeeping.Default = null;
        using var host = Host();
        var start = host.GetServices<IHostedService>().OfType<SecretsAtStart>().Single();

        await start.StartAsync(TestContext.Current.CancellationToken);
        var running = SecretKeeping.Default;
        await start.StopAsync(TestContext.Current.CancellationToken);
        var stopped = SecretKeeping.Default;
        SecretKeeping.Default = before;

        Assert.Same(host.GetRequiredService<ISecrets>(), running);
        Assert.Null(stopped);
    }

    [Fact]
    public void A_server_host_hashes_a_password_column_and_checks_it_against_the_hash()
    {
        using var host = Host();
        var hashes = host.GetRequiredService<IPasswordHashes>();

        var stored = hashes.Hash("correct horse");

        Assert.DoesNotContain("correct horse", stored, StringComparison.Ordinal);
        Assert.True(hashes.Verify(stored, "correct horse"));
        Assert.False(hashes.Verify(stored, "wrong"));
    }

    [Fact]
    public void A_server_host_still_accepts_a_bcrypt_hash_stored_before()
    {
        using var host = Host();
        var hashes = host.GetRequiredService<IPasswordHashes>();

        var legacy = BCrypt.Net.BCrypt.HashPassword("correct horse", 4);

        Assert.True(hashes.Verify(legacy, "correct horse"));
        Assert.False(hashes.Verify(legacy, "wrong"));
    }

    [Fact]
    public void A_secret_encrypted_again_after_a_rotation_opens_once_the_old_key_is_revoked_and_the_old_ciphertext_does_not()
    {
        var ring = Directory.CreateTempSubdirectory("rask-keys-");
        string old, again;
        Guid oldKey;
        using (var first = RingHost(ring))
        {
            old = first.GetRequiredService<ISecrets>().Protect("k-123");
            var keys = first.GetRequiredService<IKeyManager>();
            oldKey = keys.GetAllKeys().Single().KeyId;
            keys.CreateNewKey(DateTimeOffset.UtcNow.AddSeconds(-1), DateTimeOffset.UtcNow.AddDays(90));
        }
        // A running host keeps its key ring for a while: the step runs where the new key is the default — the next start.
        using (var second = RingHost(ring))
        {
            var secrets = second.GetRequiredService<ISecrets>();
            again = secrets.Protect(secrets.Unprotect(old));
            second.GetRequiredService<IKeyManager>().RevokeKey(oldKey, "rotated out");
        }

        // The ring as the next start reads it back from the volume, the revocation included.
        using var restarted = RingHost(ring);
        var reread = restarted.GetRequiredService<ISecrets>();
        var opened = reread.Unprotect(again);
        var refused = Record.Exception(() => reread.Unprotect(old));
        ring.Delete(recursive: true);

        Assert.NotEqual(old, again);
        Assert.Equal("k-123", opened);
        Assert.IsAssignableFrom<CryptographicException>(refused);
    }

    private static ServiceProvider RingHost(DirectoryInfo ring)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection().SetApplicationName("rask-ring-test").PersistKeysToFileSystem(ring);
        DataHostSeams.Add(services);
        return services.BuildServiceProvider();
    }
}
