using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK382: a request written in the call that leaves out what its entry may not be called without — over the requests
///     the generator really writes, so what they say of themselves is what is asked.
/// </summary>
public class LeftOutMemberAnalyzerTests
{
    private static string Source(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Threading;
        using System.Threading.Tasks;
        using Rask.Data;
        using Rask.Values;

        namespace Fleet
        {
            public sealed partial record Plate(string Value) : Text(Value, MaxLength: 10);

            public sealed partial class Truck : Aggregate<Guid>
            {
                private Truck() { }
                public Plate Plate { get; private set; } = null!;
                public int Axles { get; private set; }
                public bool Insured { get; private set; }
                public bool Active { get; private set; } = true;
                public string? Note { get; private set; }
                public DateTimeOffset? Since { get; private set; } = Rask.Clock.Now;
                public HasMany<Wheel> Wheels { get; } = [];

                public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r);
                public void Update(UpdateRequest r) => base.Update(r);
            }

            public sealed class Wheel : Entity<Guid>
            {
                private Wheel() { }
                public decimal Pressure { get; private set; }
                public string? Brand { get; private set; }
            }

            public sealed partial class Van : Aggregate<Guid>
            {
                private Van() { }
                public int Seats { get; private set; }
                public static Task<Van> Create(int seats, string? note) => Create<Van>(() => new Van { Seats = seats });
                public void Board(int riders, string? driver, int stops = 2, string? route = null, DateOnly day = default) { Seats -= riders; }
                public void Load(IReadOnlyList<Crate> crates, bool chilled) { }
            }

            public sealed record Crate(string Label, decimal Weight, string? Owner, int Stacked = 1);

            public static class Page
            {
                private static Truck.CreateRequest Model = new();

                public static async Task Run(Guid id, CancellationToken ct)
                {
                    {{body}}
                }
            }
        }
        """;

    [Theory]
    [InlineData("await Truck.Create(new() { Plate = \"A\" });", "CreateRequest", "'Axles', 'Insured'")]
    [InlineData("await Truck.Create(new(), ct);", "CreateRequest", "'Plate', 'Axles', 'Insured'")]
    [InlineData("await Truck.Create(new Truck.CreateRequest { Plate = \"A\", Axles = 2 });", "CreateRequest", "'Insured'")]
    [InlineData("await Truck.Create([new() { Plate = \"A\", Axles = 2, Insured = false }, new() { Plate = \"B\", Insured = true }]);", "CreateRequest", "'Axles'")]
    [InlineData("await Truck.Create(new() { Plate = \"A\", Axles = 2, Insured = true, Wheels = [new() { Brand = \"Bar\" }] });", "WheelsRow", "'Pressure'")]
    [InlineData("await Van.Create(new Van.CreateRequest { Note = \"x\" });", "CreateRequest", "'Seats'")]
    [InlineData("await Van.Create(new Van.CreateRequest { Seats = 4 });", "CreateRequest", "'Note'")]
    [InlineData("await Van.Board(id, new Van.BoardRequest { Riders = 2, Route = \"7\" });", "BoardRequest", "'Driver'")]
    [InlineData("await Van.Load(id, new Van.LoadRequest());", "LoadRequest", "'Crates', 'Chilled'")]
    [InlineData("await Van.Load(id, new Van.LoadRequest { Chilled = true, Crates = [new() { Label = \"a\", Weight = 1 }] });", "CratesRow", "'Owner'")]
    public async Task A_request_written_in_the_call_says_all_its_entry_may_not_be_called_without(string body, string type, string left)
    {
        var said = await AnalyzeAsync(body);

        var diagnostic = Assert.Single(said);
        Assert.Equal(("RASK382", DiagnosticSeverity.Error), (diagnostic.Id, diagnostic.Severity));
        Assert.StartsWith("This " + type + " leaves out " + left + ", which may not be left out", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("await Truck.Create(new() { Plate = \"A\", Axles = 0, Insured = false });")]
    [InlineData("Truck.CreateRequest held = new(); held.Axles = 2; await Truck.Create(held);")]
    [InlineData("await Truck.Create(Model);")]
    [InlineData("await Truck.Update(id, new() { Note = \"x\" });")]
    [InlineData("await Van.Board(id, new Van.BoardRequest { Riders = 2, Driver = null });")]
    [InlineData("await Van.Load(id, new Van.LoadRequest { Chilled = false, Crates = [new() { Label = \"a\", Weight = 1, Owner = null }] });")]
    [InlineData("var held = new Van.BoardRequest(); held.Riders = 2; await Van.Board(id, held);")]
    [InlineData("await Truck.Update(id, new() { Wheels = [new() { Id = id, Brand = \"Bar\" }] });")]
    public async Task One_that_says_all_one_held_and_an_update_are_not_reported(string body)
    {
        Assert.Empty(await AnalyzeAsync(body));
    }

    private static async Task<IReadOnlyList<Diagnostic>> AnalyzeAsync(string body)
    {
        var run = GeneratorHarness.Run(
            Source(body),
            [new OperationGenerator(), new BelongsToGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

        Assert.Empty(run.GeneratedCompileErrors());
        return await run.OutputCompilation()
            .WithAnalyzers([new LeftOutMemberAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
    }
}
