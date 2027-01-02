using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK374: a tenant scope that can outlive the work it was opened for.</summary>
public sealed class TenantScopeLifetimeAnalyzerTests
{
    private static string Source(string body, string members = "") => $$"""
        using System;
        using System.Threading;
        using System.Threading.Tasks;
        using Rask.Data;
        namespace Fleet;
        public sealed class Tenant : Aggregate<Guid>, ITenant
        {
            private Tenant() { }
        }
        public static class TenantUse
        {
            extension(Tenant)
            {
                public static IDisposable Use(Guid id) => new System.IO.MemoryStream();
            }
        }
        public sealed class Admin
        {
            private IDisposable? _held;
            private static Task Send() => Task.CompletedTask;
            private static Task<int> Count() => Task.FromResult(1);
            private static void Keep(IDisposable scope) => scope.Dispose();
            {{members}}
            public async Task Run(Guid id, bool across)
            {
                {{body}}
                await Task.CompletedTask;
            }
        }
        """;

    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string body, string members = "") =>
        ModelStateAnalyzerHarness.RunAsync(new TenantScopeLifetimeAnalyzer(), Source(body, members));

    [Theory]
    [InlineData("using (Tenant.Across()) { await Send(); }")]
    [InlineData("using var scope = Tenant.Use(id); await Send();")]
    [InlineData("using (var none = Tenant.None()) { await Send(); }")]
    [InlineData("using (across ? Tenant.Across() : Tenant.Use(id)) { await Send(); }")]
    [InlineData("using var scope = across ? Tenant.Across() : null; await Send();")]
    [InlineData("using ((Tenant.Across())) { await Send(); }")]
    [InlineData("using (Tenant.Across()) { var n = await Count(); await Send().ConfigureAwait(false); }")]
    [InlineData("await Task.Run(async () => { using (Tenant.Across()) { await Send(); } });")]
    [InlineData("using (Tenant.Across()) { var pending = Send(); await pending; }")]
    public async Task A_scope_a_using_holds_and_ends_with_its_work_is_clean(string body)
    {
        var diagnostics = await Analyzed(body);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("var scope = Tenant.Across(); scope.Dispose();", "Tenant.Across()", "is stored in a variable")]
    [InlineData("_held = Tenant.Use(id);", "Tenant.Use(id)", "is stored")]
    [InlineData("Keep(Tenant.None());", "Tenant.None()", "is passed on")]
    [InlineData("Tenant.Across();", "Tenant.Across()", "is not held by a using")]
    [InlineData("Func<IDisposable> later = () => Tenant.Across(); later().Dispose();", "Tenant.Across()", "is returned from a lambda")]
    public async Task A_scope_no_using_holds_is_RASK374(string body, string flagged, string how)
    {
        var diagnostics = await Analyzed(body);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK374", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(flagged, diagnostic.Flagged());
        Assert.StartsWith($"'{flagged}' {how} — a tenant scope rides the flow", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_scope_returned_from_a_helper_is_RASK374()
    {
        var diagnostics = await Analyzed("", "public static IDisposable In(Guid id) => Tenant.Use(id);");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Tenant.Use(id)", diagnostic.Flagged());
        Assert.Contains("is returned", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("using (Tenant.Across()) { _ = Send(); }", "Send()")]
    [InlineData("using (Tenant.Across()) { _ = Task.Run(() => Send()); }", "Task.Run(() => Send())")]
    [InlineData("using var scope = Tenant.Use(id); Send();", "Send()")]
    [InlineData("using (Tenant.None()) { ThreadPool.QueueUserWorkItem(_ => { }); }", "ThreadPool.QueueUserWorkItem(_ => { })")]
    public async Task Work_started_inside_a_scope_and_not_awaited_is_RASK374(string body, string flagged)
    {
        var diagnostics = await Analyzed(body);

        var diagnostic = Assert.Single(diagnostics, d => d.Id == "RASK374");
        Assert.Equal(flagged, diagnostic.Flagged());
        Assert.Contains("and not awaited, so it keeps the scope after the block ends", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Work_dropped_outside_any_scope_is_not_this_rule()
    {
        var diagnostics = await Analyzed("_ = Send(); using (Tenant.Across()) { await Send(); }");

        Assert.Empty(diagnostics);
    }
}
