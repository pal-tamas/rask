using Microsoft.Extensions.DependencyInjection;
using Rask.Jobs;
using Rask.Values;

namespace Rask.Server.Tests.App;

/// <summary>
///     <c>dotnet App.dll rask jobs busy</c>: the uninterruptible jobs running now, one a line, and an exit code a deploy reads —
///     0 none, 3 some, 1 when the jobs could not be read (never taken for none).
/// </summary>
public sealed class AppCommandJobsBusyTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Running_uninterruptible_jobs_are_listed_one_a_line_and_exit_three()
    {
        var id = Guid.Parse("01937a2b-0000-7000-8000-000000000001");
        var started = Moment.At(new DateTimeOffset(2026, 11, 28, 9, 14, 3, TimeSpan.Zero));
        await using var services = With(new StaticWork([new UninterruptibleRun(id, "AtPrinter", "printer-7", started), new UninterruptibleRun(id, "Sweep", null, null)]));
        using var output = new StringWriter();

        var exit = await AppCommand.RunAsync(services, ["rask", "jobs", "busy"], output, TextWriter.Null, Token);

        Assert.Equal(AppCommand.Busy, exit);
        Assert.Equal(
            [$"AtPrinter {id} in lane printer-7, started 2026-11-28T09:14:03Z", $"Sweep {id}"],
            output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    [Fact]
    public async Task No_running_uninterruptible_job_says_nothing_and_exits_zero()
    {
        await using var services = With(new StaticWork([]));
        using var output = new StringWriter();

        var exit = await AppCommand.RunAsync(services, ["rask", "jobs", "busy"], output, TextWriter.Null, Token);

        Assert.Equal(0, exit);
        Assert.Empty(output.ToString());
    }

    [Fact]
    public async Task An_app_with_the_jobs_battery_off_is_never_busy()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();

        var exit = await AppCommand.RunAsync(services, ["rask", "jobs", "busy"], TextWriter.Null, TextWriter.Null, Token);

        Assert.Equal(0, exit);
    }

    [Fact]
    public async Task Jobs_that_cannot_be_read_say_why_and_exit_one_never_zero()
    {
        await using var services = With(new FailingWork());
        using var error = new StringWriter();

        var exit = await AppCommand.RunAsync(services, ["rask", "jobs", "busy"], TextWriter.Null, error, Token);

        Assert.Equal(1, exit);
        Assert.Contains("could not read the jobs: the database is not there", error.ToString(), StringComparison.Ordinal);
    }

    private static ServiceProvider With(IUninterruptibleWork work) =>
        new ServiceCollection().AddSingleton(work).BuildServiceProvider();

    private sealed class StaticWork(IReadOnlyList<UninterruptibleRun> running) : IUninterruptibleWork
    {
        public Task<IReadOnlyList<UninterruptibleRun>> Running(CancellationToken cancellationToken) => Task.FromResult(running);
    }

    private sealed class FailingWork : IUninterruptibleWork
    {
        public Task<IReadOnlyList<UninterruptibleRun>> Running(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("the database is not there");
    }
}
