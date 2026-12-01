namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// The field shapes a control is told: each value object's <c>__Field</c>, read from its base call, and the read
/// face's <c>RaskValidation.RegisterFieldShapes</c>.
/// </summary>
public class FieldShapeGeneratorTests
{
    private const string Kind = "global::Rask.Core.Forms.FieldKind";

    private const string Source = """
        using System;
        using System.ComponentModel.DataAnnotations;
        using Rask.Data;
        using Rask.Values;
        using Range = Rask.Values.Range;
        namespace Shop;

        public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 100, MinLength: 2);
        public sealed partial record Plate(string Value) : Text(Value, MaxLength: 20, Upper: true);
        public sealed partial record PostCode(string Value) : Text(Value, Pattern: @"^\d{4}$");
        public sealed partial record Grade(string Value) : Text(Value, Pattern: "^[A-F]$", Upper: true);
        public sealed partial record Litres(decimal Value) : Number(Value, Min: 1, Max: 999.5m, Scale: 2);
        public sealed partial record Pieces(long Value) : Integer(Value, Min: 0, Max: 1000);
        public sealed partial record InvoiceDay(DateOnly Value) : Day(Value, NotAfterToday: true);
        public sealed partial record FuelingMoment(DateTime Value) : Moment(Value, NotAfterNow: true);
        public sealed partial record KmRange(int Start, int End) : Range(Start, End, Strict: true, Min: 0, Max: 9999);
        public sealed partial record Shift(DateTime From, DateTime? To) : Range(From, To);
        public sealed partial record Hours(double From, double To) : Range(From, To, Max: 533.01);
        public readonly record struct DepotId(Guid Value);
        public enum Fuel { Diesel, [Display(Name = "Petrol (95)")] Petrol }

        public sealed class Depot : Aggregate<DepotId>
        {
            private Depot() { }
            public string Name { get; private set; } = "";
        }

        public sealed class Trip : Aggregate<Guid>
        {
            private Trip() { }
            public DriverName Driver { get; private set; } = DriverName.Create("Ada");
            public Litres Fuelled { get; private set; } = Litres.Create(1);
            public Pieces Count { get; private set; } = Pieces.Create(0);
            public InvoiceDay? Invoiced { get; private set; }
            public FuelingMoment? FuelledAt { get; private set; }
            public KmRange Km { get; private set; } = KmRange.Create(0, 1);
            public Shift? Worked { get; private set; }
            public Fuel Fuel { get; private set; }
            public DepotId Depot { get; private set; }
            public string Note { get; private set; } = "";
            [EmailAddress, StringLength(80, MinimumLength = 5)] public string Contact { get; private set; } = "";
            [Editable(false), UIHint("Switch")] public bool Locked { get; private set; }
            [MaxLength(50)] public DriverName Second { get; private set; } = DriverName.Create("Bea");
            [DisplayFormat(ConvertEmptyStringToNull = false), DataType(DataType.MultilineText)] public string? Remark { get; private set; }
            [DataType(DataType.Date)] public DateTime Started { get; private set; }
            [Phone, Editable(false)] public Fuel Spare { get; private set; }
            public Plate Plate { get; private set; } = Plate.Create("ABC123");
            public PostCode Post { get; private set; } = PostCode.Create("1234");
            [RegularExpression("^[A-Z]{2}$")] public string Country { get; private set; } = "HU";
            [Display(Name = "Distance"), DisplayFormat(DataFormatString = "{0:N1}", NullDisplayText = "n/a"), ScaffoldColumn(false)]
            public decimal? Distance { get; private set; }
        }
        """;

    private static GeneratorRun Run() =>
        GeneratorHarness.Run(
            Source,
            [new ValueObjectFactoryGenerator(), new ModelInputGenerator()],
            ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore"]);

    private static GeneratorRun RunWithReadFaces() =>
        GeneratorHarness.Run(
            Source,
            [new ValueObjectFactoryGenerator(), new ModelInputGenerator(), new ReadModelGenerator()],
            ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore"]);

    [Theory]
    [InlineData("DriverName", Kind + ".Text, MaxLength: 100, MinLength: 2")]
    [InlineData("Plate", Kind + ".Text, MaxLength: 20) { Upper = true });")]
    [InlineData("Litres", Kind + ".Number, Min: 1m, Max: 999.5m, Scale: 2")]
    [InlineData("Pieces", Kind + ".Integer, Min: 0m, Max: 1000m")]
    [InlineData("InvoiceDay", Kind + ".Day, NotAfterToday: true")]
    [InlineData("FuelingMoment", Kind + ".Moment, NotAfterNow: true")]
    [InlineData("KmRange", Kind + ".Range, Min: 0m, Max: 9999m, Strict: true, Start: \"Start\", End: \"End\", Ends: " + Kind + ".Integer")]
    [InlineData("Shift", Kind + ".Range, Start: \"From\", End: \"To\")")]
    [InlineData("Hours", Kind + ".Range, Max: 533.01m, Start: \"From\", End: \"To\", Ends: " + Kind + ".Number")]
    public void Each_value_object_tells_its_field_the_rules_its_base_call_states(string name, string shape)
    {
        var run = Run();

        var generated = run.GeneratedSource(name + ".Value.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("\"Value\", new global::Rask.Core.Forms.FieldShape(" + shape, generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_objects_pattern_is_told_as_one_the_whole_trimmed_text_matches()
    {
        var run = Run();

        var post = run.GeneratedSource("PostCode.Value.g.cs");
        var grade = run.GeneratedSource("Grade.Value.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "new global::Rask.Core.Forms.FieldShape(" + Kind + ".Text) { Pattern = global::Rask.Core.Forms.HtmlPattern.Found(\"^\\\\d{4}$\", trimmed: true) });",
            post, StringComparison.Ordinal);
        Assert.DoesNotContain("Pattern =", grade, StringComparison.Ordinal);
    }

    [Fact]
    public void A_read_face_carries_how_a_list_shows_each_member_and_registers_its_shape()
    {
        var run = RunWithReadFaces();

        var face = run.GeneratedSource("Shop_TripRead.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "[global::System.ComponentModel.DataAnnotations.DisplayAttribute(Name = \"Distance\")]"
            + "[global::System.ComponentModel.DataAnnotations.DisplayFormatAttribute(DataFormatString = \"{0:N1}\", NullDisplayText = \"n/a\")]"
            + "[global::System.ComponentModel.DataAnnotations.ScaffoldColumnAttribute(false)]",
            face, StringComparison.Ordinal);
        Assert.Contains("RegisterFieldShapes(typeof(global::Shop.TripRead), ShapeOf);", face, StringComparison.Ordinal);
        Assert.Contains("\"Driver\" => global::Shop.DriverName.__Field,", face, StringComparison.Ordinal);
        Assert.Contains("\"Second\" => __Within(global::Shop.DriverName.__Field, 50, null),", face, StringComparison.Ordinal);
        Assert.Contains(
            "\"Distance\" => new global::Rask.Core.Forms.FieldShape(" + Kind + ".Number) { Format = \"{0:N1}\", NullText = \"n/a\", Listed = false },",
            face, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Note\" =>", face, StringComparison.Ordinal);
    }
}
