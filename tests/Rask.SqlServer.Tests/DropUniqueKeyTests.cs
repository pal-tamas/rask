using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Rask.Data;

namespace Rask.SqlServer.Tests;

/// <summary>The SQL SqlServer writes for <c>b.DropUniqueKey(…)</c>, and for a plain <c>DropIndex</c>, read without a server.</summary>
public sealed class DropUniqueKeyTests
{
    private static readonly IServiceProvider Services = new ConfigurationServices(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:ConnectionStrings:App"] = "Server=unused;Database=unused" }).Build());

    [Fact]
    public void A_unique_key_is_dropped_in_either_form_and_in_none()
    {
        using var db = Open();
        var builder = new MigrationBuilder(db.Database.ProviderName);
        builder.DropUniqueKey("uq_tanks_name", "tanks", "fleet");

        var sql = Generate(db, builder.Operations);

        Assert.Contains("IF OBJECT_ID(N'[fleet].[uq_tanks_name]', N'UQ') IS NOT NULL", sql, StringComparison.Ordinal);
        Assert.Contains("DROP INDEX [uq_tanks_name] ON [fleet].[tanks];", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_plain_drop_index_is_ef_cores_own()
    {
        using var db = Open();
        var plain = new DropIndexOperation { Name = "uq_tanks_name", Table = "tanks", Schema = "fleet" };

        var sql = Generate(db, [plain]);

        Assert.Contains("DROP INDEX [uq_tanks_name] ON [fleet].[tanks];", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("IF ", sql, StringComparison.Ordinal);
    }

    private static string Generate(DbContext db, IReadOnlyList<MigrationOperation> operations) =>
        string.Concat(db.GetService<IMigrationsSqlGenerator>().Generate(operations, db.Model).Select(static c => c.CommandText));

    private static EmptyContext Open() => new(new DbContextOptionsBuilder<EmptyContext>().UseRaskSqlServer(Services).Options);

    private sealed class EmptyContext(DbContextOptions<EmptyContext> options) : DbContext(options);

    // Just the configuration: that is all the provider asks for.
    private sealed class ConfigurationServices(IConfiguration configuration) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IConfiguration) ? configuration : null;
    }
}
