using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
/// DataAnnotations on a property that holds a value object: [MaxLength], [StringLength] and [Precision] give its
/// column their own facet over the value object's, [Required] makes it NOT NULL, and the generated Create asks each
/// attribute beside the value object's rule.
/// </summary>
public sealed class AttributedValueObjectTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task An_attribute_on_the_property_gives_the_column_its_facet_over_the_value_objects()
    {
        await using var database = await StartDatabaseAsync();

        var type = database.Context.Model.FindEntityType(typeof(Granary))!;

        Assert.Equal(50, type.FindProperty(nameof(Granary.Keeper))!.GetMaxLength());
        Assert.Equal(10, type.FindProperty(nameof(Granary.Deputy))!.GetMaxLength());
        Assert.Equal((12, 3), (type.FindProperty(nameof(Granary.Stock))!.GetPrecision(), type.FindProperty(nameof(Granary.Stock))!.GetScale()));
        Assert.False(type.FindProperty(nameof(Granary.Badge))!.IsNullable);
        Assert.Equal(RigLimits.Chip, type.FindProperty(nameof(Granary.Badge))!.GetMaxLength());
    }

    [Fact]
    public async Task The_generated_create_asks_the_attribute_on_the_value_object_property()
    {
        await using var database = await StartDatabaseAsync();
        var token = TestContext.Current.CancellationToken;

        var tighterAttribute = await Assert.ThrowsAsync<RaskValidationException>(
            () => Create(deputy: new string('x', 11), token: token));
        var missing = await Assert.ThrowsAsync<RaskValidationException>(() => Create(badge: null, token: token));
        var created = await Create(token: token);

        Assert.Contains("10", Assert.Single(Failures(tighterAttribute), f => f.Field == "Deputy").Message, StringComparison.Ordinal);
        Assert.Equal(["Badge"], Failures(missing).Select(f => f.Field));
        Assert.Equal("B1", (await database.Load<Granary>(created.Id, token))!.Badge!.Value);
    }

    private static Task<Granary> Create(string deputy = "Bea", string? badge = "B1", CancellationToken token = default) =>
        Granary.Create(
            keeper: RigDriver.Create("Ada"), deputy: RigDriver.Create(deputy), stock: RigLitres.Create(5m),
            badge: badge is null ? null : RigChip.Create(badge), cancellationToken: token);

    private static IEnumerable<(string Field, string Message)> Failures(RaskValidationException refused) =>
        refused.Failures.Select(f => (f.Fields.Single(), f.Message));

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
