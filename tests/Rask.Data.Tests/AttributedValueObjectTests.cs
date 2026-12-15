using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
/// A property that holds a value object: its column takes the value object's length, EF's [Precision] on the property
/// gives it its own over the value object's, and one held without <c>?</c> is NOT NULL.
/// </summary>
public sealed class AttributedValueObjectTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task The_value_object_gives_the_column_its_length_and_precision_on_the_property_wins()
    {
        await using var database = await StartDatabaseAsync();

        var type = database.Context.Model.FindEntityType(typeof(Granary))!;

        Assert.Equal(20, type.FindProperty(nameof(Granary.Keeper))!.GetMaxLength());
        Assert.Equal((12, 3), (type.FindProperty(nameof(Granary.Stock))!.GetPrecision(), type.FindProperty(nameof(Granary.Stock))!.GetScale()));
        Assert.False(type.FindProperty(nameof(Granary.Badge))!.IsNullable);
        Assert.Equal(RigLimits.Chip, type.FindProperty(nameof(Granary.Badge))!.GetMaxLength());
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
