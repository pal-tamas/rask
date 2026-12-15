namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// The read face holds the value objects the aggregate holds, as their own types and nullable as declared: a value of
/// one, a value of several, one kept whole as JSON, Rask's own times — and still the columns of one that holds a secret.
/// </summary>
public class ReadFaceValueObjectTests
{
    private const string Fleet = """
        using System;
        using System.Collections.Generic;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        using Rask.Values;
        namespace Fleet;
        public sealed partial record Plate(string Value) : Text(Value, MaxLength: 12);
        public sealed partial record Litres(decimal Value) : Number(Value, Min: 0, Scale: 2);
        public sealed partial record Odometer(long Value) : Integer(Value, Min: 0);
        public sealed partial record ServiceDay(DateOnly Value) : Day(Value);
        public sealed partial record FueledAt(DateTime Value) : Moment(Value);
        public sealed partial record Rank(int Value) : Value;
        public sealed record Money(decimal Amount, string Currency);
        public sealed record Settings(int Interval, string Mode);
        public sealed partial record VehicleKey(string Value) : Secret;
        public sealed record Access(string Login, VehicleKey Token);
        public readonly partial record struct VehicleId(int Value);
        public sealed class Vehicle : Aggregate<VehicleId>, ISoftDeletes
        {
            public Timestamp CreatedAt { get; }
            public Timestamp UpdatedAt { get; }

            private Vehicle() { }
            public Plate Plate { get; private set; } = null!;
            public Litres? Tank { get; private set; }
            public Odometer Km { get; private set; } = null!;
            public ServiceDay? Serviced { get; private set; }
            public FueledAt? LastFueled { get; private set; }
            public Rank Rank { get; private set; } = null!;
            public Money Price { get; private set; } = new(0m, "HUF");
            public Money? Deposit { get; private set; }
            public Settings Settings { get; private set; } = new(1, "auto");
            public Access Access { get; private set; } = null!;
            public static void Configure(EntityTypeBuilder<Vehicle> b) => b.Json(v => v.Settings);
        }
        public sealed class Fueling : Aggregate<Guid>
        {
            private Fueling() { }
            public VehicleId VehicleId { get; private set; }
        }
        """;

    private static GeneratorRun Run() =>
        GeneratorHarness.Run(Fleet, [new ValueObjectFactoryGenerator(), new ReadModelGenerator()], "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

    [Theory]
    [InlineData("public global::Fleet.Plate Plate { get; init; } = null!;")]
    [InlineData("public global::Fleet.Litres? Tank { get; init; }")]
    [InlineData("public global::Fleet.Odometer Km { get; init; } = null!;")]
    [InlineData("public global::Fleet.ServiceDay? Serviced { get; init; }")]
    [InlineData("public global::Fleet.FueledAt? LastFueled { get; init; }")]
    [InlineData("public global::Fleet.Rank Rank { get; init; } = null!;")]
    public void A_value_object_of_one_value_is_its_own_type_on_the_face(string member)
    {
        var run = Run();

        var face = run.GeneratedSource("Fleet_VehicleRead");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(member, face, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_object_of_one_value_reads_its_own_converted_column()
    {
        var registry = Run().GeneratedSource("__RaskReadModelRegistry");

        Assert.Contains("ReadColumnMapping(\"Plate\", \"Plate\", \"Plate\")", registry, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Plate.Value\"", registry, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_object_of_several_values_is_its_own_type_mapped_whole()
    {
        var run = Run();

        var face = run.GeneratedSource("Fleet_VehicleRead");
        var registry = run.GeneratedSource("__RaskReadModelRegistry");

        Assert.Contains("public global::Fleet.Money Price { get; init; } = null!;", face, StringComparison.Ordinal);
        Assert.Contains("public global::Fleet.Money? Deposit { get; init; }", face, StringComparison.Ordinal);
        Assert.DoesNotContain("PriceAmount", face, StringComparison.Ordinal);
        Assert.Contains("ReadColumnMapping(\"Price\", \"Price\", \"Price\", whole: true)", registry, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_object_kept_whole_as_json_is_its_own_type_on_its_json_column()
    {
        var run = Run();

        var face = run.GeneratedSource("Fleet_VehicleRead");
        var registry = run.GeneratedSource("__RaskReadModelRegistry");

        Assert.Contains("public global::Fleet.Settings Settings { get; init; } = null!;", face, StringComparison.Ordinal);
        Assert.Contains("ReadColumnMapping(\"Settings\", \"Settings\", \"Settings\", whole: true)", registry, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_object_holding_a_secret_is_still_its_columns_without_the_secret()
    {
        var face = Run().GeneratedSource("Fleet_VehicleRead");

        Assert.Contains("public string AccessLogin { get; init; } = null!;", face, StringComparison.Ordinal);
        Assert.DoesNotContain("AccessToken", face, StringComparison.Ordinal);
        Assert.DoesNotContain("global::Fleet.Access Access", face, StringComparison.Ordinal);
    }

    [Fact]
    public void Rasks_own_times_are_timestamps_on_the_face()
    {
        var face = Run().GeneratedSource("Fleet_VehicleRead");

        Assert.Contains("public global::Rask.Values.Timestamp CreatedAt { get; init; } = null!;", face, StringComparison.Ordinal);
        Assert.Contains("public global::Rask.Values.Timestamp UpdatedAt { get; init; } = null!;", face, StringComparison.Ordinal);
        Assert.Contains("public global::Rask.Values.Timestamp? DeletedAt { get; init; }", face, StringComparison.Ordinal);
    }

    [Fact]
    public void A_typed_id_stays_a_key_with_its_navigation()
    {
        var face = Run().GeneratedSource("Fleet_FuelingRead");

        Assert.Contains("public global::Fleet.VehicleId VehicleId { get; init; }", face, StringComparison.Ordinal);
        Assert.Contains("public global::Fleet.VehicleRead Vehicle { get; init; } = null!;", face, StringComparison.Ordinal);
    }

    [Fact]
    public void A_picker_reads_the_text_a_value_object_holds()
    {
        var run = Run();

        var face = run.GeneratedSource("Fleet_VehicleRead");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "Choices(global::System.Linq.Expressions.Expression<global::System.Func<global::Fleet.VehicleRead, global::Rask.Values.Text>> text",
            face,
            StringComparison.Ordinal);
    }
}
