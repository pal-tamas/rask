using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

// RASK350: an [OffThread] method taken as a delegate is invoked where no interceptor reaches, so it runs on the thread
// that invokes it; a call, in a lambda or not, is intercepted and says nothing.
public sealed class OffThreadDelegateAnalyzerTests
{
    private const string Workbooks = """
        using System;
        using System.Threading.Tasks;
        using Rask;
        namespace Demo;

        public static class Workbooks
        {
            [OffThread]
            public static Task<string> Ping() => Task.FromResult("pong");

            public static Task<string> Plain() => Task.FromResult("plain");
        }
        """;

    [Fact]
    public async Task An_off_thread_method_taken_as_a_delegate_is_a_RASK350_warning_where_it_is_taken()
    {
        var source = Workbooks + """
            public static class Page
            {
                public static Func<Task<string>> Later() => Workbooks.Ping;
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new OffThreadDelegateAnalyzer(), source);

        var reported = Assert.Single(diagnostics);
        Assert.Equal("RASK350", reported.Id);
        Assert.Equal(DiagnosticSeverity.Warning, reported.Severity);
        Assert.Equal("Workbooks.Ping", reported.Flagged());
        Assert.Contains("() => Workbooks.Ping(…)", reported.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_call_a_lambda_making_the_call_nameof_and_an_unmarked_method_group_are_quiet()
    {
        var source = Workbooks + """
            public static class Page
            {
                public static Task<string> Now() => Workbooks.Ping();

                public static Func<Task<string>> Later() => () => Workbooks.Ping();

                public static string Named() => nameof(Workbooks.Ping);

                public static Func<Task<string>> Other() => Workbooks.Plain;
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new OffThreadDelegateAnalyzer(), source);

        Assert.Empty(diagnostics);
    }
}
