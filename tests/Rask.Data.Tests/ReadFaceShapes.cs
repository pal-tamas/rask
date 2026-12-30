using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.ReadFaces;

// Linked into Rask.Providers.E2E.Tests as well, so the read face's columns and queries are proved on every provider.

public sealed partial record HouseboatPlate(string Value) : Text(Value, MaxLength: 12);

public sealed partial record HouseboatLitres(decimal Value) : Number(Value, Min: 0, Scale: 2, Precision: 9);

public sealed partial record HouseboatAxles(long Value) : Integer(Value, Min: 2, Max: 9);

public sealed partial record HouseboatInspected(DateOnly Value) : Day(Value);

public sealed partial record HouseboatPacked(DateTime Value) : Moment(Value);

public sealed record HouseboatPrice(decimal Amount, string Currency);

public sealed record HouseboatSettings(int Interval, string Mode);

public readonly partial record struct HouseboatId(int Value);

/// <summary>An aggregate holding one value object of each kind a read face keeps as itself.</summary>
public sealed class Houseboat : Aggregate<HouseboatId>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    private Houseboat() { }

    public HouseboatPlate Plate { get; private set; }

    public HouseboatLitres? Yard { get; private set; }

    public HouseboatAxles Axles { get; private set; }

    public HouseboatInspected? Inspected { get; private set; }

    public HouseboatPacked? Packed { get; private set; }

    public HouseboatPrice Price { get; private set; } = new(0m, "HUF");

    public HouseboatPrice? Deposit { get; private set; }

    public HouseboatSettings Settings { get; private set; } = new(1, "auto");

    public static void Configure(EntityTypeBuilder<Houseboat> b) => b.Json(t => t.Settings);

    public new void Delete() => base.Delete();
}

/// <summary>A row pointing at a flatbed by its typed id: the read face joins it.</summary>
public sealed class HouseboatTrip : Aggregate<Guid>
{
    private HouseboatTrip() { }

#pragma warning disable RASK269 // the read face's join over a hand-held typed id is what this shape tests
    public HouseboatId HouseboatId { get; private set; }
#pragma warning restore RASK269
}

/// <summary>
/// The columns a read face reads, set beside the ones the write model maps for the same table: name, store type and
/// whether each holds NULL. A face reads a subset of them — never a column the table has not got, nor one typed or nulled
/// differently — so a read face that keeps its value objects as themselves asks the database for exactly what it did.
/// </summary>
public static class ReadFaceColumns
{
    /// <summary>
    ///     Every column a read face of <paramref name="read" /> reads that its table does not have as written — of each table
    ///     both models map (a face of an entity the write context does not hold reads nothing).
    /// </summary>
    public static IReadOnlyList<string> Differences(DbContext write, DbContext read)
    {
        var written = write.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var faced = read.GetService<IDesignTimeModel>().Model.GetRelationalModel();

        return
        [
            .. faced.Tables.Where(table => written.FindTable(table.Name, table.Schema) is not null).SelectMany(table => table.Columns.Select(column => (Read: Of(column), Written: WrittenAs(written, table, column), Name: $"{table.Name}.{column.Name}")))
                .Where(static c => c.Read != c.Written)
                .Select(static c => $"{c.Name}: read {c.Read}, written {c.Written}"),
        ];
    }

    private static string WrittenAs(IRelationalModel written, ITable table, IColumn column) =>
        written.FindTable(table.Name, table.Schema)?.FindColumn(column.Name) is { } w ? Of(w) : "none";

    /// <summary>The columns the read face of <paramref name="face" /> reads.</summary>
    public static IReadOnlyList<string> Of(DbContext read, Type face)
    {
        var entity = read.GetService<IDesignTimeModel>().Model.FindEntityType(face)!;
        var table = read.GetService<IDesignTimeModel>().Model.GetRelationalModel().FindTable(entity.GetTableName()!, entity.GetSchema())!;
        return [.. table.Columns.Select(static c => c.Name)];
    }

    private static string Of(IColumn column) => $"{column.StoreType} {(column.IsNullable ? "NULL" : "NOT NULL")}";
}
