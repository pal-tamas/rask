using System.Globalization;
using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK351 over the last markers: <c>IBelongsTo&lt;Tenant&gt;</c>, <c>ITenant</c> and <c>IUser</c>, each named with what
///     replaces it.
/// </summary>
public class RetiredTenancyMarkerAnalyzerTests
{
    // IBelongsTo is gone from Rask.Data, so a snippet that still says it binds it to nothing — as an app's would.
    private static Task<IReadOnlyList<Diagnostic>> Analyze(string source) =>
        ModelStateAnalyzerHarness.RunAsync(new RetiredMarkerAnalyzer(), source, unbound: ["CS0246", "CS0234"]);

    [Theory]
    [InlineData("IBelongsTo<Shop>")]
    [InlineData("Rask.Data.IBelongsTo<Shop>")]
    public async Task IBelongsTo_is_RASK351_naming_the_Tenant_reference_that_replaces_it(string marker)
    {
        var source = $$"""
            using Rask.Data;
            namespace Yard;
            public sealed class Shop : TenantAggregate<int> { }
            public sealed class Invoice : Aggregate<int>, {{marker}} { }
            """;

        var diagnostics = await Analyze(source);

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK351");
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(marker, diagnostic.Flagged());
        Assert.Contains("'public BelongsTo<Tenant> Tenant { get; }'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ITenant_is_RASK351_naming_the_TenantAggregate_base()
    {
        const string source = """
            using Rask.Data;
            namespace Yard;
            public sealed class Shop : Aggregate<int>, ITenant { }
            """;

        var diagnostics = await Analyze(source);

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK351");
        Assert.Equal("ITenant", diagnostic.Flagged());
        Assert.Contains("'TenantAggregate<TKey>'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task IUser_is_RASK351_naming_the_UserAggregate_base_and_the_optional_Tenant()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Yard;
            public sealed class Member : Aggregate<Guid>, IUser { }
            """;

        var diagnostics = await Analyze(source);

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK351");
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        Assert.Equal("IUser", diagnostic.Flagged());
        Assert.Contains("'UserAggregate<TKey>'", message, StringComparison.Ordinal);
        Assert.Contains("'public BelongsTo<Tenant>? Tenant { get; }'", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tenant_on_its_base_and_a_row_with_its_Tenant_reference_are_told_nothing()
    {
        const string source = """
            using Rask.Data;
            namespace Yard;
            public sealed class Shop : TenantAggregate<int> { }
            public sealed class Invoice : Aggregate<int>
            {
                public BelongsTo<Shop> Tenant { get; }
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK351");
    }

    [Fact]
    public async Task An_apps_own_IBelongsTo_ITenant_and_IUser_are_told_nothing()
    {
        const string source = """
            using Rask.Data;
            namespace Yard;
            public interface IBelongsTo<T>;
            public interface ITenant;
            public interface IUser;
            public sealed class Shop : Aggregate<int>, Yard.ITenant { }
            public sealed class Member : Aggregate<int>, Yard.IUser { }
            public sealed class Invoice : Aggregate<int>, IBelongsTo<Shop> { }
            """;

        var diagnostics = await Analyze(source);

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK351");
    }
}
