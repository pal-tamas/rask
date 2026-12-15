using System.Diagnostics;
using System.Text;

namespace Rask.Providers.E2E.Tests;

/// <summary>
/// The CLI's box scripts (<c>src/Rask.Cli/Rehearsal/*.sh</c>) run here as the CLI runs them on the box: their settings
/// first as single-quoted assignments (an array for a list), then the script, under a passwordless sudo — against a
/// PostgreSQL container of the fact's own.
/// </summary>
internal static class BoxScripts
{
    /// <summary>Why the box scripts cannot run here, or null: they need Linux, the run's PostgreSQL and a passwordless sudo.</summary>
    internal static async Task<string?> SkipReasonAsync() =>
        !Postgres.Available ? Postgres.SkipReason
        : !OperatingSystem.IsLinux() ? "the box scripts are Linux's (GNU find, stat, df, sed)"
        : (await RunAsync("sudo", ["-n", "true"])).Exit != 0 ? "needs a passwordless sudo, as the box's root steps do"
        : null;

    /// <summary>Runs <paramref name="script"/>'s <paramref name="step"/> as root with <paramref name="settings"/>.</summary>
    internal static async Task<(int Exit, string Output)> StepAsync(
        string script, string name, IReadOnlyDictionary<string, object> settings, string step, params string[] arguments)
    {
        var text = await File.ReadAllTextAsync(Path.Combine(RepositoryRoot(), "src", "Rask.Cli", "Rehearsal", script));
        var rendered = new StringBuilder("#!/usr/bin/env bash\n");
        foreach (var (key, value) in settings)
        {
            rendered.Append(key).Append('=').Append(value switch
            {
                string single => Quote(single),
                IEnumerable<string> list => "(" + string.Join(' ', list.Select(Quote)) + ")",
                _ => Quote(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? ""),
            }).Append('\n');
        }

        return await RunAsync("sudo", ["-n", "bash", "-c", rendered.Append(text).ToString(), name, step, .. arguments]);
    }

    /// <summary>The script's own text, for a setting that installs it.</summary>
    internal static string Text(string script) => File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "Rask.Cli", "Rehearsal", script));

    /// <summary>psql as postgres inside <paramref name="container"/>, on <paramref name="database"/>; asserts it ran.</summary>
    internal static async Task<string> PsqlAsync(string container, string database, string sql)
    {
        var (exit, output) = await RunAsync("docker", ["exec", container, "psql", "-U", "postgres", "-d", database, "-X", "-q", "-At", "-v", "ON_ERROR_STOP=1", "-c", sql]);
        Assert.True(exit == 0, output);
        return output.Trim();
    }

    /// <summary>The files under <paramref name="directory"/>, read as root.</summary>
    internal static async Task<IReadOnlyList<string>> SudoFilesAsync(string directory) =>
        (await RunAsync("sudo", ["-n", "find", directory, "-type", "f"])).Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Runs <paramref name="file"/>; its exit code and its output and errors together.</summary>
    internal static async Task<(int Exit, string Output)> RunAsync(string file, IReadOnlyList<string> arguments)
    {
        var info = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start " + file);
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output + await error);
    }

    private static string Quote(string value) => "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    private static string RepositoryRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Rask.slnx")))
        {
            root = root.Parent;
        }

        return root?.FullName ?? throw new InvalidOperationException("No Rask.slnx above " + AppContext.BaseDirectory);
    }
}
