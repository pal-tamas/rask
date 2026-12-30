using System.Diagnostics;
using System.Net;
using System.Text;
using Rask.Cli.Dev;
using Rask.Cli.Scaffolding;
using Rask.Hosting.Shared;
using Rask.TestSupport;

namespace Rask.Cli.E2E.Tests;

/// <summary>
///     The real <c>rask dev</c> on a scaffolded app: in a terminal, on <c>https://&lt;name&gt;.test</c> once its one question
///     is said yes to, and without one on the address <c>--urls</c> gives.
/// </summary>
/// <remarks>
///     <see cref="DevHostLinuxE2ETests" /> proves each change to the machine; this proves the app is told where to listen, over
///     its own launch profile, and is reached there with nothing told about the certificate. It changes the machine as that one
///     does, so it runs where that one does, and never beside it.
/// </remarks>
[Collection(DevHostLinuxE2ETests.Machine)]
public sealed class DevHostRunsE2ETests
{
    private const string Name = "DevHostShop";
    private static readonly TimeSpan FirstBuild = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task An_app_answers_on_its_test_name_in_a_terminal_and_on_the_address_it_is_given_without_one()
    {
        Assert.SkipUnless(DevHostLinuxE2ETests.Enabled && CliBuildE2E.Enabled, DevHostLinuxE2ETests.SkipReason);
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The Linux dev host only applies to Linux.");
        var (feed, version) = await CliBuildE2E.LocalFeed.Value;
        var temp = Path.Combine(Path.GetTempPath(), "rask-dev-runs", Guid.NewGuid().ToString("N"));
        try
        {
            var project = Path.Combine(temp, Name);
            Scaffold(project, feed, version);
            var address = $"https://{DevHostName.From(Name)}/";

            // util-linux's script is the terminal: without one rask asks nothing and stays on localhost.
            await using (var terminal = Run("script", ["-qefc", $"dotnet '{Cli}' dev --no-open", "/dev/null"], project))
            {
                await terminal.Says("Set that up now?");
                await terminal.Answer("\r");
                await terminal.Answers(address);
            }

            var given = $"http://127.0.0.1:{LoopbackPort.Reserve(IPAddress.Loopback)}/";
            await using var told = Run("dotnet", [Cli, "dev", "--no-open", "--urls", given], project);
            await told.Answers(given);
        }
        finally
        {
            CliBuildE2E.TryDeleteDirectory(temp);
        }
    }

    private static string Cli => typeof(DevHostSetup).Assembly.Location;

    private static void Scaffold(string project, string feed, string version)
    {
        var fs = new SystemFileSystem();
        foreach (var file in ProjectGenerator.GenerateServer(project, Name, new ServerBatteries(), version).Files)
        {
            fs.CreateDirectory(Path.GetDirectoryName(file.Path)!);
            if (file.Bytes is { } bytes)
            {
                File.WriteAllBytes(file.Path, bytes);
            }
            else
            {
                fs.WriteAllText(file.Path, file.Content);
            }
        }

        CliBuildE2E.WriteNuGetConfig(fs, project, feed);
        // The profile's own addresses are what an app listens on when nobody says otherwise.
        Assert.Contains("applicationUrl", File.ReadAllText(Path.Combine(project, "Properties", "launchSettings.json")), StringComparison.Ordinal);
    }

    private static Running Run(string file, IReadOnlyList<string> arguments, string directory) => new(file, arguments, directory);

    /// <summary><c>rask dev</c> under way, and all it has said.</summary>
    private sealed class Running : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly StringBuilder _said = new();
        private readonly Lock _gate = new();

        public Running(string file, IReadOnlyList<string> arguments, string directory)
        {
            var start = new ProcessStartInfo(file)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = directory,
            };
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            _process = Process.Start(start)!;
            _ = Drain(_process.StandardOutput);
            _ = Drain(_process.StandardError);
        }

        private string Said
        {
            get
            {
                lock (_gate)
                {
                    return _said.ToString();
                }
            }
        }

        public Task Says(string text) => Until(() => Task.FromResult(Said.Contains(text, StringComparison.Ordinal)), $"it to say \"{text}\"");

        public async Task Answer(string keys)
        {
            await _process.StandardInput.WriteAsync(keys);
            await _process.StandardInput.FlushAsync();
        }

        // curl, told nothing of the certificate: the machine's own store is what it asks.
        public Task Answers(string address) => Until(
            async () =>
            {
                var answer = await new ProcessRunner().CaptureAsync(
                    "curl", ["--silent", "--show-error", "--max-time", "20", address], workingDirectory: null, TestContext.Current.CancellationToken);
                return answer.ExitCode == 0 && answer.StandardOutput.Contains("Hello, Rask!", StringComparison.Ordinal);
            },
            $"the app to answer on {address}");

        public async ValueTask DisposeAsync()
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                await _process.WaitForExitAsync();
            }

            _process.Dispose();
        }

        private async Task Until(Func<Task<bool>> holds, string what)
        {
            try
            {
                await WaitFor.True(async () => _process.HasExited || await holds(), FirstBuild, what);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Assert.Fail($"{e.Message}\n--- rask dev said ---\n{Said}");
            }

            Assert.False(_process.HasExited, $"rask dev ended while the test waited for {what}.\n--- it said ---\n{Said}");
        }

        private async Task Drain(StreamReader reader)
        {
            var buffer = new char[4096];
            while (await reader.ReadAsync(buffer) is > 0 and var read)
            {
                lock (_gate)
                {
                    _said.Append(buffer, 0, read);
                }
            }
        }
    }
}
