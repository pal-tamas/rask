using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Rask.Server.Tests.App;

/// <summary>
///     A host wired by hand answers <c>dotnet App.dll rask …</c> as a <see cref="RaskApp" /> does: the command runs and the
///     process ends with its code before anything of the host starts — so <c>rask deploy</c>'s one-off
///     <c>rask db pending</c> never starts the server, and never applies the migration it was asking about.
/// </summary>
public sealed class AppCommandLifetimeTests : IDisposable
{
    private readonly LedgerDatabase _db = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_command_runs_instead_of_the_start_and_ends_the_process_with_its_code()
    {
        using var host = HandWired();
        var inner = new RecordingLifetime();
        int? exited = null;
        var lifetime = new AppCommandLifetime(inner, host.Services, static () => ["rask", "db", "pending"], code => exited = code);

        await lifetime.WaitForStartAsync(Token);

        Assert.Equal(0, exited);
        Assert.False(inner.Waited, "the host's own lifetime never let the start go on");
        Assert.True(await _db.IsEmpty(), "asking what is pending applied nothing");
    }

    [Fact]
    public async Task Without_a_command_the_host_starts_as_it_always_did()
    {
        using var host = HandWired();
        var inner = new RecordingLifetime();
        int? exited = null;
        var lifetime = new AppCommandLifetime(inner, host.Services, static () => ["--urls", "http://+:8080"], code => exited = code);

        await lifetime.WaitForStartAsync(Token);

        Assert.Null(exited);
        Assert.True(inner.Waited);
    }

    [Fact]
    public void The_host_builder_s_lifetime_is_wrapped_once_however_often_it_is_asked()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddRaskData<LedgerContext>(o => o.UseSqlite(_db.Connection)).OwnsSchema();

        AppCommandLifetime.Register(builder.Services);
        using var host = builder.Build();

        Assert.Single(builder.Services, static d => d.ServiceType == typeof(IHostLifetime));
        Assert.IsType<AppCommandLifetime>(host.Services.GetRequiredService<IHostLifetime>());
    }

    [Fact]
    public async Task A_hand_wired_host_that_owns_its_schema_lists_what_is_pending()
    {
        using var host = HandWired();
        using var output = new StringWriter();

        var exit = await AppCommand.RunAsync(host.Services, ["rask", "db", "pending"], output, TextWriter.Null, Token);

        Assert.Equal(0, exit);
        Assert.Equal([LedgerBaseline.Id, LedgerMemo.Id], output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    public void Dispose() => _db.Dispose();

    private IHost HandWired()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddRaskData<LedgerContext>(o => o.UseSqlite(_db.Connection)).OwnsSchema();
        return builder.Build();
    }

    private sealed class RecordingLifetime : IHostLifetime
    {
        public bool Waited { get; private set; }

        public Task WaitForStartAsync(CancellationToken cancellationToken)
        {
            Waited = true;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
