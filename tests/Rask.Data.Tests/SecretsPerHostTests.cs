namespace Rask.Data.Tests;

/// <summary>Two hosts in one process: what a host's own hosted service writes outside any work is that host's to encrypt.</summary>
public sealed class SecretsPerHostTests
{
    [Fact]
    public async Task A_hosts_own_start_flow_keeps_its_secrets_whatever_host_started_after()
    {
        var first = new Named("first");
        var second = new Named("second");
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationToken = TestContext.Current.CancellationToken;

        var inFirst = Task.Run(async () =>
        {
            SecretKeeping.StartHost(first);
            await secondStarted.Task;
            return SecretKeeping.Current;
        }, cancellationToken);
        var inSecond = await Task.Run(() =>
        {
            SecretKeeping.StartHost(second);
            return SecretKeeping.Current;
        }, cancellationToken);
        secondStarted.SetResult();

        Assert.Same(first, await inFirst);
        Assert.Same(second, inSecond);
    }

    private sealed class Named(string name) : ISecrets
    {
        public string Protect(string plaintext) => name + ":" + plaintext;

        public string Unprotect(string stored) => stored[(name.Length + 1)..];
    }
}
