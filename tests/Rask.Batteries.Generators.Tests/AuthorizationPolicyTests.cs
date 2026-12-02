using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     Every authorization handler of the app is registered with a policy named after its requirement, so an aggregate's
///     <c>[Authorize(Policy = nameof(OwnsShelf))]</c> is met with nothing registered by hand; a policy nothing registers
///     is RASK216, and an authorization check naming no write of the aggregate RASK217.
/// </summary>
public class AuthorizationPolicyTests
{
    private const string Handlers = """
        using System;
        using System.Threading.Tasks;
        using Microsoft.AspNetCore.Authorization;
        using Rask.Data;
        namespace Shop
        {
            public sealed record OwnsShelf : IAuthorizationRequirement;

            public sealed class OwnsShelfHandler : AuthorizationHandler<OwnsShelf, Shelf>
            {
                protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, OwnsShelf requirement, Shelf resource) =>
                    Task.CompletedTask;
            }

            public sealed class Opening : IAuthorizationRequirement
            {
                public Opening(int hour) => Hour = hour;
                public int Hour { get; }
            }

            public sealed class OpeningHandler : AuthorizationHandler<Opening>
            {
                protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, Opening requirement) => Task.CompletedTask;
            }

            {{SHELF}}
        }
        """;

    [Fact]
    public void Every_handler_is_registered_with_a_policy_named_after_its_requirement()
    {
        var run = Run(Handlers.Replace("{{SHELF}}", Shelf("[Authorize(Policy = nameof(OwnsShelf))]"), StringComparison.Ordinal));

        var generated = run.GeneratedSource("RaskAuthorizationPolicies");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("typeof(global::Shop.OwnsShelfHandler), lifetime)", generated, StringComparison.Ordinal);
        Assert.Contains("options.AddPolicy(\"OwnsShelf\", static policy => policy.Requirements.Add(new global::Shop.OwnsShelf()));", generated, StringComparison.Ordinal);
        Assert.Contains("if (options.GetPolicy(\"OwnsShelf\") is null)", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_requirement_with_no_parameterless_constructor_is_not_registered()
    {
        var run = Run(Handlers.Replace("{{SHELF}}", Shelf(""), StringComparison.Ordinal));

        var generated = run.GeneratedSource("RaskAuthorizationPolicies");

        Assert.DoesNotContain("OpeningHandler", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Opening\"", generated, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_policy_met_by_a_handler_of_the_app_is_not_RASK216()
    {
        var source = Handlers.Replace("{{SHELF}}", Shelf("[Authorize(Policy = nameof(OwnsShelf))]"), StringComparison.Ordinal);

        var diagnostics = await Analyze(source);

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK216");
    }

    [Fact]
    public async Task A_policy_added_by_hand_is_not_RASK216()
    {
        var source = Handlers.Replace("{{SHELF}}", Shelf("[Authorize(Policy = \"Curators\")]") + """
            public static class Policies
            {
                public static void Add(AuthorizationOptions options) => options.AddPolicy("Curators", p => p.RequireRole("Curator"));
            }
            """, StringComparison.Ordinal);

        var diagnostics = await Analyze(source);

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK216");
    }

    [Theory]
    [InlineData("[Authorize(Policy = \"Nobody\")]", "'Shelf' asks the policy 'Nobody'")]
    [InlineData("[Authorize(Policy = nameof(Opening))]", "'Shelf' asks the policy 'Opening'")]
    public async Task A_policy_nothing_registers_is_RASK216(string attribute, string message)
    {
        var source = Handlers.Replace("{{SHELF}}", Shelf(attribute), StringComparison.Ordinal);

        var diagnostics = await Analyze(source);

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK216");
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains(message, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_authorization_check_naming_a_write_of_the_aggregate_is_not_RASK217()
    {
        var source = Handlers.Replace("{{SHELF}}", Shelf("") + Check("nameof(Shelf.Empty)") , StringComparison.Ordinal);

        var diagnostics = await Analyze(source);

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK217");
    }

    [Theory]
    [InlineData("\"Sink\"")]
    [InlineData("nameof(Shelf.IsFull)")]
    public async Task An_authorization_check_naming_no_write_of_the_aggregate_is_RASK217(string operation)
    {
        var source = Handlers.Replace("{{SHELF}}", Shelf("") + Check(operation), StringComparison.Ordinal);

        var diagnostics = await Analyze(source);

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK217");
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("'Shelf' has no write named", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    private static string Shelf(string attribute) => $$"""
        {{attribute}}
        public sealed class Shelf : Aggregate<Guid>, IVersioned
        {
            public string Name { get; private set; } = "";
            public void Empty() => Name = "";
            public bool IsFull() => Name.Length > 0;
        }
        """;

    // A check of the app's own shape, as Current.IsAuthorized and Authorize(…) take it.
    private static string Check(string operation) => $$"""
        public static class Checks
        {
            public static Task<bool> IsAuthorized<T>(T resource, string operation) where T : class => Task.FromResult(true);
            public static Task<bool> Ask(Shelf shelf) => IsAuthorized(shelf, {{operation}});
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new AuthorizationPolicyGenerator(), new OperationGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational",
            "Microsoft.AspNetCore.Authorization", "Microsoft.Extensions.Options", "Microsoft.Extensions.DependencyInjection.Abstractions");

    private static async Task<IReadOnlyList<Diagnostic>> Analyze(string source) =>
        await Run(source).Compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new AuthorizeAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
}
