using System.Diagnostics;
using Rask.Site.E2E.Tests.Infrastructure;

namespace Rask.Server.E2E.Tests.Infrastructure;

/// <summary>
///     The new kit's sample (tests/Rask.Ui.Sample) as the app it is, in a process of its own: this project draws with the old
///     kit, and in its namespace <c>Ui</c> can be only one of the two.
/// </summary>
internal sealed class SampleApp : IAsyncDisposable
{
    private const string Listening = "Now listening on: ";

    private readonly Process _app;

    private SampleApp(Process app, string baseUrl) => (_app, BaseUrl) = (app, baseUrl);

    public string BaseUrl { get; }

    /// <summary>Starts it on a free port, and answers once it says which.</summary>
    /// <param name="wiring">Its first arguments: <c>by-hand</c> and a root, for a host without RaskApp.</param>
    public static async Task<SampleApp> StartAsync(params string[] wiring)
    {
        var folder = Path.Combine(Repository.Root, "tests", "Rask.Ui.Sample");
        var built = new DirectoryInfo(AppContext.BaseDirectory);
        var dll = Path.Combine(folder, "bin", built.Parent!.Name, built.Name, "Rask.Ui.Sample.dll");
        Assert.True(File.Exists(dll), $"{dll} is not built; this project's own build builds it.");

        var app = new Process
        {
            StartInfo = new("dotnet", [dll, .. wiring, "--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Microsoft.Hosting.Lifetime=Information"])
            {
                WorkingDirectory = folder,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                Environment = { ["ASPNETCORE_ENVIRONMENT"] = "Development" },
            },
        };
        var address = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var said = new List<string>();
        app.OutputDataReceived += (_, line) => Hear(line.Data);
        app.ErrorDataReceived += (_, line) => Hear(line.Data);
        app.EnableRaisingEvents = true;
        app.Exited += (_, _) => address.TrySetException(new InvalidOperationException("The sample ended: " + Said()));
        app.Start();
        app.BeginOutputReadLine();
        app.BeginErrorReadLine();

        return new SampleApp(app, await address.Task);

        void Hear(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (said)
            {
                said.Add(line);
            }

            if (line.IndexOf(Listening, StringComparison.Ordinal) is var at and >= 0)
            {
                address.TrySetResult(line[(at + Listening.Length)..].Trim());
            }
        }

        string Said()
        {
            lock (said)
            {
                return string.Join('\n', said);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _app.Kill(entireProcessTree: true);
        await _app.WaitForExitAsync();
        _app.Dispose();
    }
}
