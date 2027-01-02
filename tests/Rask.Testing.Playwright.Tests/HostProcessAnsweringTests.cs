using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Rask.Testing.Playwright.Tests;

/// <summary>
///     How a site waits for its app: an app that answers its health check with an error while it starts is asked again,
///     on the test's own health endpoint, so the order of the answers is the test's and not the app's start-up speed.
/// </summary>
public sealed class HostProcessAnsweringTests
{
    [Fact]
    public async Task An_app_that_answers_an_error_while_it_starts_is_asked_again_until_it_answers_healthy()
    {
        using var health = new HealthAnswers(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        await using var app = HostProcess.Start(new ProcessStartInfo("sleep", "600"));

        var answered = await app.Answering(health.Url, TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

        Assert.True(answered);
        Assert.Equal(2, health.Asked);
    }

    // A health endpoint that gives its answers in order, the last one from then on.
    private sealed class HealthAnswers : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly HttpStatusCode[] _answers;
        private readonly Task _serving;
        private int _asked;

        public HealthAnswers(params HttpStatusCode[] answers)
        {
            _answers = answers;
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _listener.Prefixes.Add($"http://localhost:{port}/");
            _listener.Start();
            Url = new Uri($"http://localhost:{port}/health");
            _serving = ServeAsync();
        }

        public Uri Url { get; }

        public int Asked => Volatile.Read(ref _asked);

        public void Dispose()
        {
            _listener.Close();
            _serving.GetAwaiter().GetResult();
        }

        private async Task ServeAsync()
        {
            while (true)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }

                var asked = Interlocked.Increment(ref _asked);
                context.Response.StatusCode = (int)_answers[Math.Min(asked, _answers.Length) - 1];
                context.Response.Close();
            }
        }
    }
}
