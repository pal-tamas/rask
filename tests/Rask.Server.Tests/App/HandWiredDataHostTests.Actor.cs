using Microsoft.Extensions.Logging;

namespace Rask.Server.Tests.App;

public sealed partial class HandWiredDataHostTests
{
    [Fact]
    public async Task Every_line_a_signed_in_request_logs_says_its_user_and_an_anonymous_one_names_nobody()
    {
        var scopes = new ScopeLog();
        using var host = await StartAsync(scopes: scopes);

        Assert.Equal("hello", await GetAsync(host, "/external/api/hello", tenant: 7, user: Alice));
        var signedIn = scopes.Lines.Where(static l => l.Category == "Terminals.Hello").ToList();
        Assert.Equal("hello", await GetAsync(host, "/external/api/hello", tenant: 7));
        var anonymous = scopes.Lines.Where(static l => l.Category == "Terminals.Hello").Skip(signedIn.Count).ToList();

        // The principal carries no name, so its user's id stands for it.
        Assert.Contains($"actor={Alice:D}", Assert.Single(signedIn).Scopes);
        Assert.DoesNotContain(Assert.Single(anonymous).Scopes, static s => s.StartsWith("actor=", StringComparison.Ordinal));
    }

    /// <summary>Every line logged, by category, with the scopes it was logged in.</summary>
    private sealed class ScopeLog : ILoggerProvider, ISupportExternalScope
    {
        private readonly List<(string Category, IReadOnlyList<string> Scopes)> _lines = [];
        private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

        public IReadOnlyList<(string Category, IReadOnlyList<string> Scopes)> Lines
        {
            get { lock (_lines) { return [.. _lines]; } }
        }

        public ILogger CreateLogger(string categoryName) => new Logger(categoryName, this);

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

        public void Dispose()
        {
        }

        private sealed class Logger(string category, ScopeLog owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => owner._scopes.Push(state);

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var scopes = new List<string>();
                owner._scopes.ForEachScope(static (scope, list) => list.Add(scope?.ToString() ?? ""), scopes);
                lock (owner._lines) { owner._lines.Add((category, scopes)); }
            }
        }
    }
}
