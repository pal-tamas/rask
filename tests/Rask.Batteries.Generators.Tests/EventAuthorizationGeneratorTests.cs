using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Tests;

/// <summary>Who may publish an event across a transport: every handler's <c>[Authorize]</c>, combined.</summary>
public sealed class EventAuthorizationGeneratorTests
{
    private const string Preamble = """
        using System;
        using System.Threading;
        using System.Threading.Tasks;
        using Rask.Cqrs;
        namespace Demo;

        public sealed record OrderShipped(Guid OrderId, string Status) : IEvent;
        """;

    [Fact]
    public void A_handler_s_authorization_governs_publishing()
    {
        var run = CodecRun("Rask.Cqrs.TestTransport", """
            public sealed record OrderPlaced(Guid OrderId) : IEvent;
            [AllowAnonymous]
            public sealed class OrderPlacedHandler : IEventHandler<OrderPlaced>
            {
                public Task Handle(OrderPlaced n) => Task.CompletedTask;
            }
            """);

        var codecs = run.GeneratedSource("__RaskCqrsCodecs");
        Assert.Contains("AllowAnonymous = true,", codecs, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_Authorize_on_a_handler_reaches_the_manifest()
    {
        // #1178: one policy and one roles string were kept per type, so the last attribute won.
        var run = CodecRun("Rask.Cqrs.TestTransport", """
            public sealed record Charge(Guid OrderId) : ICommand;
            [Authorize(Policy = "members")]
            [Authorize(Policy = "billing", Roles = "admin,owner")]
            [Authorize(Roles = "finance")]
            public sealed class ChargeHandler : ICommandHandler<Charge>
            {
                public Task Handle(Charge c) => Task.CompletedTask;
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        var codecs = run.GeneratedSource("__RaskCqrsCodecs");
        Assert.Contains("Policies = [\"members\", \"billing\"],", codecs, StringComparison.Ordinal);
        Assert.Contains("RoleSets = [\"admin,owner\", \"finance\"],", codecs, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ThankYou", "ReserveStock")]
    [InlineData("ReserveStock", "ThankYou")]
    public void An_event_is_published_only_by_a_caller_every_handler_admits_whichever_handler_is_found_last(
        string first, string second)
    {
        // A publish runs every handler, but one handler's attributes were kept — the last found — so an
        // [AllowAnonymous] handler opened an event whose other handler asked for a role.
        var handlers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ThankYou"] = "[AllowAnonymous] public sealed class ThankYou : IEventHandler<OrderPlaced> { public Task Handle(OrderPlaced n) => Task.CompletedTask; }",
            ["ReserveStock"] = "[Authorize(Roles = \"admin\")] public sealed class ReserveStock : IEventHandler<OrderPlaced> { public Task Handle(OrderPlaced n) => Task.CompletedTask; }",
        };

        var run = CodecRun("Rask.Cqrs.TestTransport", "public sealed record OrderPlaced(Guid OrderId) : IEvent;\n"
                                               + handlers[first] + "\n" + handlers[second]);

        Assert.Empty(run.GeneratedCompileErrors());
        var codecs = run.GeneratedSource("__RaskCqrsCodecs");
        Assert.DoesNotContain("AllowAnonymous = true,", codecs, StringComparison.Ordinal);
        Assert.Contains("RoleSets = [\"admin\"],", codecs, StringComparison.Ordinal);
        Assert.Contains("RequiresAuthentication = true,", codecs, StringComparison.Ordinal);
        var warning = Assert.Single(run.Diagnostics, d => d.Id == "RASK124");
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
    }

    [Fact]
    public void An_event_s_handlers_each_add_what_they_ask_and_only_all_anonymous_lets_anyone_publish()
    {
        var run = CodecRun("Rask.Cqrs.TestTransport", """
            public sealed record Charged(Guid OrderId) : IEvent;
            [Authorize(Policy = "members")] public sealed class Receipt : IEventHandler<Charged> { public Task Handle(Charged n) => Task.CompletedTask; }
            [Authorize(Policy = "billing")] public sealed class Ledger : IEventHandler<Charged> { public Task Handle(Charged n) => Task.CompletedTask; }

            public sealed record Pinged(Guid Id) : IEvent;
            [AllowAnonymous] public sealed class PingA : IEventHandler<Pinged> { public Task Handle(Pinged n) => Task.CompletedTask; }
            [AllowAnonymous] public sealed class PingB : IEventHandler<Pinged> { public Task Handle(Pinged n) => Task.CompletedTask; }
            """);

        var codecs = run.GeneratedSource("__RaskCqrsCodecs");
        Assert.Contains("Policies = [\"members\", \"billing\"],", codecs, StringComparison.Ordinal);
        Assert.Equal(1, Occurrences(codecs, "AllowAnonymous = true,"));
        var warning = Assert.Single(run.Diagnostics, d => d.Id == "RASK124");
        Assert.Contains("Demo.Charged", warning.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void A_policy_name_holding_a_quote_is_written_as_a_literal()
    {
        var run = CodecRun("Rask.Cqrs.TestTransport", """
            public sealed record Poured(Guid Id) : IEvent;
            [Authorize(Policy = "say \"when\"")]
            public sealed class PouredHandler : IEventHandler<Poured> { public Task Handle(Poured n) => Task.CompletedTask; }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            """Policies = ["say \"when\""],""", run.GeneratedSource("__RaskCqrsCodecs"), StringComparison.Ordinal);
    }

    // The attributes are matched by name, so the test declares its own rather than pulling in ASP.NET.
    private static GeneratorRun CodecRun(string transport, string source) =>
        GeneratorHarness.Run(
            Preamble + """

                [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)] public sealed class AuthorizeAttribute : Attribute { public string? Policy { get; set; } public string? Roles { get; set; } }
                [AttributeUsage(AttributeTargets.Class)] public sealed class AllowAnonymousAttribute : Attribute;

                """ + source,
            new CqrsCodecGenerator(),
            "Rask.Cqrs", transport, "Rask.Wire", "Microsoft.Extensions.DependencyInjection.Abstractions");

    private static int Occurrences(string text, string value)
    {
        var count = 0;
        for (var at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
