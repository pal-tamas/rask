using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
/// A property that holds a value object: EF's [Precision] and its Configure's HasMaxLength give its column their own
/// facet over the value object's, and one held without <c>?</c> is NOT NULL.
/// </summary>
public sealed class AttributedValueObjectTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task The_property_gives_the_column_its_facet_over_the_value_objects()
    {
        await using var database = await StartDatabaseAsync();

        var type = database.Context.Model.FindEntityType(typeof(Granary))!;

        Assert.Equal(50, type.FindProperty(nameof(Granary.Keeper))!.GetMaxLength());
        Assert.Equal(10, type.FindProperty(nameof(Granary.Deputy))!.GetMaxLength());
        Assert.Equal((12, 3), (type.FindProperty(nameof(Granary.Stock))!.GetPrecision(), type.FindProperty(nameof(Granary.Stock))!.GetScale()));
        Assert.False(type.FindProperty(nameof(Granary.Badge))!.IsNullable);
        Assert.Equal(RigLimits.Chip, type.FindProperty(nameof(Granary.Badge))!.GetMaxLength());
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
