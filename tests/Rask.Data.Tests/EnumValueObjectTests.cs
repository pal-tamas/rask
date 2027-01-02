using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>What a printer pours.</summary>
public enum PrinterPackage
{
    Box,

    [Display(Name = "Bag")]
    Urea,

    Tube,
}

/// <summary>An enum held as a value object: one member over <see cref="Value" />, with a rule of its own.</summary>
public sealed partial record PrinterPackageKind(PrinterPackage Value) : Value
{
    public const string Unknown = "Choose a package the printer knows.";

    protected override IEnumerable<Problem> Rules()
    {
        if (!Enum.IsDefined(Value))
        {
            yield return Problem.Whole(Unknown);
        }
    }
}

/// <summary>A printer that takes one package, written through its factory and its generated Update.</summary>
public sealed partial class Printer : Aggregate<int>
{
    private Printer() { }

    public PrinterPackageKind Package { get; private set; }

    public PrinterPackageKind? Spare { get; private set; }

    public void Update(UpdateRequest r) => base.Update(r);

    public static Printer Loaded(PrinterPackage package, PrinterPackage? spare = null) =>
        new() { Package = PrinterPackageKind.Create(package, nameof(Package)), Spare = PrinterPackageKind.CreateOptional(spare, nameof(Spare)) };
}

/// <summary>
/// An enum as a value object is one member over <see cref="Value" />: one column of the enum's own type, queried by
/// its value, and refusing a value that is none of its members.
/// </summary>
public sealed class EnumValueObjectTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task An_enum_value_object_is_one_column_of_the_enum_and_round_trips()
    {
        await using var database = await StartDatabaseAsync();
        var token = TestContext.Current.CancellationToken;
        var printer = Printer.Loaded(PrinterPackage.Urea, spare: PrinterPackage.Tube);
        await printer.Save(cancellationToken: token);

        var stored = await database.Load<Printer>(printer.Id, token);
        var urea = await database.Context.Set<Printer>().CountAsync(p => p.Package.Value == PrinterPackage.Urea, token);

        Assert.Equal((PrinterPackage.Urea, PrinterPackage.Tube), (stored!.Package.Value, stored.Spare!.Value));
        Assert.Equal(1, urea);
        var column = database.Context.Model.FindEntityType(typeof(Printer))!.FindProperty(nameof(Printer.Package))!;
        Assert.Equal(typeof(PrinterPackage), column.GetValueConverter()!.ProviderClrType);
        Assert.DoesNotContain(database.Context.Model.FindEntityType(typeof(Printer))!.GetComplexProperties(), p => p.Name == nameof(Printer.Package));
    }

    [Fact]
    public void An_enum_value_object_refuses_a_value_that_is_not_one_of_its_members()
    {
        var refused = PrinterPackageKind.TryCreate((PrinterPackage)42, out _, out var problems);

        var urea = PrinterPackageKind.Create(PrinterPackage.Urea).ToString();

        Assert.False(refused);
        Assert.Equal([PrinterPackageKind.Unknown], problems.Select(p => p.Message));
        Assert.Equal("Urea", urea);
    }

    [Fact]
    public async Task A_printer_is_written_through_its_generated_update()
    {
        await using var database = await StartDatabaseAsync();
        var token = TestContext.Current.CancellationToken;
        var printer = Printer.Loaded(PrinterPackage.Box, spare: PrinterPackage.Urea);
        await printer.Save(cancellationToken: token);

        await Printer.Update(printer.Id, new() { Package = PrinterPackage.Tube, Spare = null }, token);

        var stored = await database.Load<Printer>(printer.Id, token);
        Assert.Equal(PrinterPackage.Tube, stored!.Package.Value);
        Assert.Null(stored.Spare);
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
