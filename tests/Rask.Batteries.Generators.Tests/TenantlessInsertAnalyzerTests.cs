using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK267: an aggregate whose TenantId is required, written inside <c>Tenant.None()</c>.</summary>
public sealed class TenantlessInsertAnalyzerTests
{
    // TODO(rm4): the source below still declares a TenantId property beside the Tenant reference, because the analyzer reads
    // "required" off the declared TenantId (Configure line, [Required], not nullable). Once a non-null Tenant reference is the
    // "required" signal, these cases become a `BelongsTo<Tenant>` / `BelongsTo<Tenant>?` Tenant and the TenantId lines go.
    private const string Nullable = "public Guid? TenantId { get; private set; }";
    private const string Required = "b.Property(x => x.TenantId).IsRequired();";

    private static string Source(string body, string configure = Required, string tenantId = Nullable) => $$"""
        using System;
        using System.ComponentModel.DataAnnotations;
        using System.Threading.Tasks;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Fleet;
        public sealed class Tenant : TenantAggregate<Guid>
        {
            private Tenant() { }
        }
        public sealed class Driver : Aggregate<Guid>
        {
            public BelongsTo<Tenant> Tenant { get; }

            private Driver() { }
            {{tenantId}}
            public string Name { get; private set; } = "";
            public static Task<Driver> Hire(string name) => Create<Driver>(() => new Driver() { Name = name });
            public static void Configure(EntityTypeBuilder<Driver> b)
            {
                {{configure}}
            }
        }
        public static class TenantUse
        {
            extension(Tenant)
            {
                public static IDisposable Use(Guid id) => new System.IO.MemoryStream();
            }
        }
        public static class DriverOperations
        {
            extension(Driver)
            {
                [System.CodeDom.Compiler.GeneratedCode("Rask.Operations", "1.0")]
                public static Task Rename(Guid id, string name) => Task.CompletedTask;
            }
        }
        public static class Admin
        {
            public static async Task Run(Driver driver)
            {
                {{body}}
            }
        }
        """;

    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string body, string configure = Required, string tenantId = Nullable) =>
        ModelStateAnalyzerHarness.RunAsync(new TenantlessInsertAnalyzer(), Source(body, configure, tenantId));

    [Theory]
    [InlineData("using (Tenant.None()) { await Driver.Hire(\"ann\"); }", "Driver.Hire(\"ann\")")]
    [InlineData("using (Tenant.None()) await driver.Save();", "driver.Save()")]
    [InlineData("using var none = Tenant.None(); await Driver.Create(driver);", "Driver.Create(driver)")]
    [InlineData("using (Tenant.None()) { using (new System.IO.MemoryStream()) { await driver.Save(); } }", "driver.Save()")]
    [InlineData("using (var none = Tenant.None()) { await driver.Save(); }", "driver.Save()")]
    public async Task A_write_of_a_required_TenantId_inside_None_is_RASK267(string body, string flagged)
    {
        var diagnostics = await Analyzed(body);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK267", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(flagged, diagnostic.Flagged());
        Assert.StartsWith("'Driver' is written inside Tenant.None(), which gives a new row no tenant, and its TenantId is required (IsRequired() in its Configure)", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("b.Property(x => x.TenantId).IsRequired(true);", Nullable, "IsRequired() in its Configure")]
    [InlineData("b.Property(\"TenantId\").IsRequired();", Nullable, "IsRequired() in its Configure")]
    [InlineData("b.Property(Columns.TenantId).IsRequired();", Nullable, "IsRequired() in its Configure")]
    [InlineData("", "[Required] public Guid? TenantId { get; private set; }", "[Required]")]
    [InlineData("", "public Guid TenantId { get; private set; }", "it is declared Guid, not Guid?")]
    public async Task Every_way_of_requiring_TenantId_is_named(string configure, string tenantId, string why)
    {
        var diagnostics = await Analyzed("using (Tenant.None()) await driver.Save();", configure, tenantId);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Contains($"its TenantId is required ({why})", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("using (Tenant.None()) await driver.Save();", "")]
    [InlineData("using (Tenant.None()) await driver.Save();", "b.Property(x => x.TenantId).IsRequired(false);")]
    [InlineData("using (Tenant.None()) await driver.Save();", "b.Property(x => x.Name).IsRequired();")]
    [InlineData("await driver.Save();", Required)]
    [InlineData("using (Tenant.Across()) await driver.Save();", Required)]
    [InlineData("using (Tenant.None()) { using (Tenant.Across()) { await driver.Save(); } }", Required)]
    [InlineData("using (Tenant.None()) { using (Tenant.Use(Guid.Empty)) { await driver.Save(); } }", Required)]
    [InlineData("using (Tenant.None()) { await Driver.Rename(Guid.Empty, \"ann\"); }", Required)]
    [InlineData("using var none = Tenant.None(); using var across = Tenant.Across(); await driver.Save();", Required)]
    [InlineData("using (Tenant.None()) { Func<Task> later = () => driver.Save(); await later(); }", Required)]
    [InlineData("await driver.Save(); using var none = Tenant.None();", Required)]
    [InlineData("using (Tenant.None()) { _ = driver.Name; }", Required)]
    public async Task A_write_that_may_belong_to_no_tenant_or_is_not_inside_None_is_left_alone(string body, string configure)
    {
        var diagnostics = await Analyzed(body, configure);

        var none = diagnostics;

        Assert.Empty(none);
    }
}
