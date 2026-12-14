using System.Text.Json;
using Rask.Cli.Scaffolding;
using static Rask.Cli.Commands.DockerCommands;

namespace Rask.Cli.Commands;

/// <summary>
/// One of the app's own commands (<c>rask db backup</c>, <c>rask db copy</c> — Rask.Server's AppCommand) run INSIDE the
/// running app container with <c>docker exec</c>: it has the app's connection strings and settings already, so neither the
/// CLI nor the box needs them — a backup from a laptop holds no production secret. The command line is the container's own
/// entrypoint (<c>dotnet App.dll</c>) followed by <c>rask …</c>.
/// </summary>
internal sealed class AppExec(IProcessRunner process, IFileSystem fileSystem, string workingDirectory)
{
    /// <summary>What a backup command exits with on an app whose database has none of the server's (Rask.Server's BackupCommands.NotHere).</summary>
    internal const int NotHere = 4;

    /// <summary>
    /// What a backup command exits with on an app on PostgreSQL (Rask.Server's BackupCommands.OnTheBox): the box takes its
    /// backups, and the app answered only where its database is (<see cref="BoxDatabase"/>).
    /// </summary>
    internal const int OnTheBox = 5;

    /// <summary>The running container to exec in and its entrypoint.</summary>
    internal sealed record Target(string Container, IReadOnlyList<string> Entrypoint);

    /// <summary>The running container of <paramref name="slug"/> (either colour), or null when none runs or its entrypoint is unreadable.</summary>
    public async Task<Target?> FindAsync(string host, string slug, CancellationToken cancellationToken)
    {
        var running = await process.CaptureAsync("docker", BuildRunningAppArguments(host, slug), workingDirectory, cancellationToken).ConfigureAwait(false);
        var container = running.ExitCode == 0
            ? running.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Order(StringComparer.Ordinal).FirstOrDefault()
            : null;
        if (container is null)
        {
            return null;
        }

        var inspected = await process.CaptureAsync("docker", BuildEntrypointArguments(host, container), workingDirectory, cancellationToken).ConfigureAwait(false);
        return inspected.ExitCode == 0 && ParseEntrypoint(inspected.StandardOutput) is { Count: > 0 } entrypoint
            ? new Target(container, entrypoint)
            : null;
    }

    /// <summary>
    /// Runs <c>rask <paramref name="command"/></c> in <paramref name="target"/>, captured. <paramref name="secrets"/> reach
    /// it through an owner-only env file read by the docker CLI here — never an argument any process listing shows.
    /// </summary>
    public async Task<ProcessResult> CaptureAsync(
        string host, Target target, IReadOnlyList<string> command, IReadOnlyList<string> secrets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        string? envFile = null;
        if (secrets.Count > 0)
        {
            envFile = Path.Combine(Path.GetTempPath(), $"rask-exec-{Guid.NewGuid():N}.env");
            fileSystem.WriteSecretText(envFile, string.Join('\n', secrets) + "\n");
        }

        try
        {
            return await process.CaptureAsync("docker", BuildAppExecArguments(host, target.Container, target.Entrypoint, command, envFile), workingDirectory, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            if (envFile is not null)
            {
                fileSystem.TryDelete(envFile);
            }
        }
    }

    /// <summary>Whether <paramref name="result"/> is an app whose Rask has no such command yet: it answered the usage, 2.</summary>
    public static bool Predates(ProcessResult result) =>
        result.ExitCode == 2 && result.StandardError.Contains("Unknown command", StringComparison.Ordinal);

    /// <summary>The entrypoint <c>docker inspect --format '{{json .Config.Entrypoint}}'</c> answered, or empty.</summary>
    internal static IReadOnlyList<string> ParseEntrypoint(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json.Trim(), CliJsonContext.Default.StringArray) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
