using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK381: an entry called with its request's members as parameters is an error that says what to write, and the quick-fix
///     writes the request — each argument under its member, a value object as the value it holds, a parameter left out still out.
/// </summary>
public class ListedRequestTests
{
    private const string Id = "RASK381";

    private static readonly string[] Assemblies = ["Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    [Fact]
    public async Task A_call_that_lists_the_members_is_RASK381_naming_the_request_to_write()
    {
        var create = await Analyzed("await Truck.Create(plate, 3);");
        var update = await Analyzed("await Truck.Update(id, version, plate, note: null);");

        var d = Assert.Single(create);
        Assert.Equal((Id, DiagnosticSeverity.Error), (d.Id, d.Severity));
        Assert.Contains("'Truck.Create(new() { Plate = …, Axles = … })'", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'Truck.Update(id, version, new() { Plate = …, Note = … })'", Assert.Single(update).GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("await Truck.Create(new() { Axles = 3 });")]
    [InlineData("await Truck.Create(new() { Axles = 3 }, ct);")]
    [InlineData("await Truck.Create(request);")]
    [InlineData("await Truck.Create(new() { Axels = 3 });")]
    [InlineData("await Truck.Update(id, version, new() { Axles = 3 });")]
    [InlineData("await Truck.Update(id, t => t.Paint());")]
    [InlineData("var lost = Missing.Of(id); await Truck.Update(id, lost, ct);")]
    [InlineData("await Truck.Create(plate, colour: 3);")]
    [InlineData("await Van.Create(\"ABC\");")]
    [InlineData("await User.Update(id, new() { FullName = \"Kovács Anna\" });")]
    [InlineData("await Van.Create(1, 2);")]
    [InlineData("var depot = new DepotRow(\"x\", 2);")]
    [InlineData("var row = new WheelRow { Pressure = 8m };")]
    public async Task A_call_of_the_request_of_another_overload_or_of_a_hand_written_opener_is_not_reported(string written)
    {
        Assert.Empty(await Analyzed(written));
    }

    [Theory]
    // By place, by name, both, and what is left out left out.
    [InlineData("await Truck.Create(\"ABC\", 3);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3 });")]
    [InlineData("await Truck.Create(\"ABC\", 3, note: \"x\");", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, Note = \"x\" });")]
    [InlineData("await Truck.Create(axles: 3, plate: \"ABC\");", "await Truck.Create(new() { Axles = 3, Plate = \"ABC\" });")]
    [InlineData("await Truck.Create(\"ABC\", 3, null);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, Note = null });")]
    [InlineData("await Truck.Create();", "await Truck.Create(new());")]
    // The token stays beside the request.
    [InlineData("await Truck.Create(\"ABC\", 3, ct);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3 }, ct);")]
    [InlineData("await Truck.Create(\"ABC\", 3, cancellationToken: ct);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3 }, cancellationToken: ct);")]
    // A value object is the value it holds.
    [InlineData("await Truck.Create(Plate.Create(\"ABC\"), 3);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3 });")]
    [InlineData("await Truck.Create(new Plate(\"ABC\"), 3);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3 });")]
    [InlineData("await Truck.Create(new(\"ABC\"), 3);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3 });")]
    [InlineData("await Truck.Create(\"ABC\", 3, builtAt: Moment.Now);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, BuiltAt = Moment.Now.Utc.UtcDateTime });")]
    [InlineData("await Truck.Create(plate, 3);", "await Truck.Create(new() { Plate = plate.Value, Axles = 3 });")]
    [InlineData("await Truck.Create(plate, 3, spare);", "await Truck.Create(new() { Plate = plate.Value, Axles = 3, Note = spare?.Value });")]
    [InlineData("await Truck.Create(id == default ? plate : Plate.Create(\"B\"), 3);", "await Truck.Create(new() { Plate = (id == default ? plate : Plate.Create(\"B\")).Value, Axles = 3 });")]
    // One of several values, made in place, is its group.
    [InlineData("await Truck.Create(\"ABC\", 3, size: Size.Create(2, high: 4));", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, Size = new() { Wide = 2, High = 4 } });")]
    [InlineData("await Truck.Create(\"ABC\", 3, size: size);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, Size = size });")]
    // Rows are the request's own.
    [InlineData("await Truck.Create(\"ABC\", 3, wheels: [new WheelRow { Pressure = 8m, Id = id }]);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, Wheels = [new() { Pressure = 8m, Id = id }] });")]
    [InlineData("await Truck.Create(\"ABC\", 3, wheels: [new WheelRow(8m, \"Bar\"), new(9m, Id: id)]);",
        "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, Wheels = [new() { Pressure = 8m, Brand = \"Bar\" }, new() { Pressure = 9m, Id = id }] });")]
    [InlineData("await Truck.Create(\"ABC\", 3, wheels: new[] { new WheelRow(8m) });", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, Wheels = [new() { Pressure = 8m }] });")]
    [InlineData("await Truck.Create(\"ABC\", 3, wheels: new List<WheelRow> { new(8m), new(9m) });",
        "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, Wheels = [new() { Pressure = 8m }, new() { Pressure = 9m }] });")]
    [InlineData("await Truck.Create(\"ABC\", 3, wheels: bars.Select(b => new WheelRow(b)));",
        "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, Wheels = [.. bars.Select(b => new Truck.CreateRequest.WheelsRow { Pressure = b })] });")]
    [InlineData("await Truck.Create(\"ABC\", 3, wheels: []);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, Wheels = [] });")]
    [InlineData("await Truck.Create(\"ABC\", 3, wheels: null);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3 });")]
    // The ids of links are a list of them.
    [InlineData("await Truck.Create(\"ABC\", 3, tagIds: ids.Where(i => i != id));", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, TagIds = [.. ids.Where(i => i != id)] });")]
    [InlineData("await Truck.Create(\"ABC\", 3, tagIds: [id]);", "await Truck.Create(new() { Plate = \"ABC\", Axles = 3, TagIds = [id] });")]
    // An update keeps its id and its version, or the aggregate in hand, before the request.
    [InlineData("await Truck.Update(id, version, \"ABC\", 3);", "await Truck.Update(id, version, new() { Plate = \"ABC\", Axles = 3 });")]
    [InlineData("await Truck.Update(id, \"ABC\", 3, ct);", "await Truck.Update(id, new() { Plate = \"ABC\", Axles = 3 }, ct);")]
    [InlineData("await Truck.Update(truck, \"ABC\", 3);", "await Truck.Update(truck, new() { Plate = \"ABC\", Axles = 3 });")]
    [InlineData("await Truck.Update(plate: \"ABC\", version: version, id: id);", "await Truck.Update(id: id, version: version, new() { Plate = \"ABC\" });")]
    [InlineData("await Truck.Update(truck.Id, truck.Version, truck.Plate, truck.Axles);", "await Truck.Update(truck.Id, truck.Version, new() { Plate = truck.Plate.Value, Axles = truck.Axles });")]
    // Comments and lines are kept.
    [InlineData("await Truck.Create(\"ABC\", /* all of them */ 3);", "await Truck.Create(new() { Plate = \"ABC\", /* all of them */ Axles = 3 });")]
    [InlineData("""
                // The first one.
                        var made = await Truck.Create(
                            Plate.Create("ABC"), // as painted
                            // counted twice
                            3,
                            cancellationToken: ct); // done
                """,
        """
                // The first one.
                        var made = await Truck.Create(new()
                        {
                            Plate = "ABC", // as painted
                            // counted twice
                            Axles = 3
                        }, cancellationToken: ct); // done
                """)]
    // The app's user, whose entries Rask.Auth runs and no opener opens.
    [InlineData("await User.Create(\"kovacs\", \"Password1\", \"Kovács Anna\");", "await User.Create(new() { Name = \"kovacs\", Password = \"Password1\", FullName = \"Kovács Anna\" });")]
    [InlineData("await User.Update(id, version, \"kovacs\", null, fullName: \"Kovács Anna\", ct);", "await User.Update(id, version, new() { Name = \"kovacs\", Password = null, FullName = \"Kovács Anna\" }, ct);")]
    // A call in another's argument is rewritten with it.
    [InlineData("await Truck.Create((await Truck.Create(\"A\", 1)).Plate, 3);", "await Truck.Create(new() { Plate = (await Truck.Create(new() { Plate = \"A\", Axles = 1 })).Plate.Value, Axles = 3 });")]
    public async Task The_fix_writes_the_request(string written, string expected)
    {
        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(new ListedRequestAnalyzer(), new ListedRequestCodeFixProvider(), Id, Source(written), Assemblies);

        Assert.Equal(Source(expected), fixed_);
    }

    [Theory]
    [InlineData("await Truck.Create(\"ABC\", 3, wheels: held);")]
    [InlineData("await Truck.Create(\"ABC\", 3, wheels: [held[0]]);")]
    [InlineData("await Truck.Create(\"ABC\", 3, wheels: [.. held]);")]
    public async Task The_fix_is_not_offered_where_the_request_cannot_be_told_what_the_argument_holds(string written)
    {
        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(new ListedRequestAnalyzer(), new ListedRequestCodeFixProvider(), Id, Source(written), Assemblies);

        Assert.False(offered);
    }

    [Theory]
    [InlineData("var row = new WheelRow(8m, Id: id);", "var row = new WheelRow { Pressure = 8m, Id = id };")]
    [InlineData("WheelRow row = new(8m, null);", "WheelRow row = new() { Pressure = 8m, Brand = null };")]
    [InlineData("var load = new Load(\"x\", bars.Select(b => new WheelRow(b)));", "var load = new Load(\"x\", bars.Select(b => new WheelRow { Pressure = b }));")]
    public async Task A_row_of_a_draft_made_by_parameters_sets_its_members(string written, string expected)
    {
        var said = await Analyzed(written);

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(new ListedRequestAnalyzer(), new ListedRequestCodeFixProvider(), Id, Source(written), Assemblies);

        Assert.StartsWith("'WheelRow' takes no parameters any more — write 'new WheelRow { Pressure = …", Assert.Single(said).GetMessage(), StringComparison.Ordinal);
        Assert.Equal(Source(expected), fixed_);
    }

    [Fact]
    public async Task The_request_is_named_where_two_openers_would_take_a_new()
    {
        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new ListedRequestAnalyzer(), new ListedRequestCodeFixProvider(), Id, Source("await Lorry.Create(\"ABC\", 3);"), Assemblies);

        Assert.Equal(Source("await Lorry.Create(new Lorry.CreateRequest { Plate = \"ABC\", Axles = 3 });"), fixed_);
    }

    [Fact]
    public async Task Fix_all_rewrites_every_call_of_a_document_one_within_another_too()
    {
        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new ListedRequestAnalyzer(), new ListedRequestCodeFixProvider(), Id,
            Source("await Truck.Create(\"A\", 1);\n        await Truck.Update((await Truck.Create(\"B\", 2)).Id, \"C\");\n        await Truck.Create(\"ABC\", 3, wheels: held);"), Assemblies);

        Assert.Equal(
            Source("await Truck.Create(new() { Plate = \"A\", Axles = 1 });\n        await Truck.Update((await Truck.Create(new() { Plate = \"B\", Axles = 2 })).Id, new() { Plate = \"C\" });\n        await Truck.Create(\"ABC\", 3, wheels: held);"),
            fixed_);
    }

    private static async Task<IReadOnlyList<Diagnostic>> Analyzed(string body) =>
        [.. await CodeFixHarness.AnalyzerDiagnosticsAsync(new ListedRequestAnalyzer(), Source(body), Assemblies)];

    // The requests and the entries are the generator's, which does not run here, so they are written out as it writes them.
    private static string Source(string body) => $$"""
        #nullable enable
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading;
        using System.Threading.Tasks;
        using Rask.Data;
        using Rask.Values;
        namespace Fleet;

        public sealed record Plate(string Value) { public static Plate Create(string value) => new(value); }

        public sealed record Size(int Wide, int High) { public static Size Create(int wide, int high) => new(wide, high); }

        [System.CodeDom.Compiler.GeneratedCode("Rask.Operations", "1")]
        public sealed record WheelRow { public decimal Pressure { get; init; } public string? Brand { get; init; } public Guid? Id { get; init; } }

        public sealed record DepotRow(string Name);

        public sealed record Load(string Name, IEnumerable<WheelRow> Wheels);

        public sealed class Truck : Aggregate<Guid>
        {
            public Plate Plate { get; private set; } = null!;
            public int Axles { get; private set; }
            public void Paint() { }
            public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r);
            public void Update(UpdateRequest r) => base.Update(r);

            public sealed class CreateRequest
            {
                public string? Plate { get; set; }
                public int Axles { get; set; }
                public string? Note { get; set; }
                public DateTime? BuiltAt { get; set; }
                public SizeFields Size { get; set; } = new();
                public List<WheelsRow> Wheels { get; set; } = [];
                public List<Guid> TagIds { get; set; } = [];
                public sealed class SizeFields { public int? Wide { get; set; } public int? High { get; set; } public static implicit operator SizeFields(Size? value) => new(); }
                public sealed class WheelsRow { public decimal Pressure { get; set; } public string? Brand { get; set; } public Guid? Id { get; set; } }
            }

            public sealed class UpdateRequest
            {
                public RowVersion? Version { get; set; }
                public string? Plate { get; set; }
                public int Axles { get; set; }
                public string? Note { get; set; }
            }
        }

        public sealed class Lorry : Aggregate<Guid>
        {
            public static Task<Lorry> Create(CreateRequest r) => Create<Lorry>(r);
            public static Task<Lorry> Create(Size s) => Create<Lorry>(() => new Lorry());
            public sealed class CreateRequest { public string? Plate { get; set; } public int Axles { get; set; } }
        }

        public sealed class User : Aggregate<Guid>, IUser
        {
            public sealed class CreateRequest { public string Name { get; set; } = ""; public string Password { get; set; } = ""; public string? FullName { get; set; } }

            public sealed class UpdateRequest
            {
                public RowVersion? Version { get; set; }
                public string Name { get; set; } = "";
                public string? Password { get; set; }
                public string? FullName { get; set; }
            }
        }

        public sealed class Van : Aggregate<Guid>
        {
            public static Task<Van> Create(string plate) => Create<Van>(() => new Van());
            public sealed class CreateRequest { public string? Plate { get; set; } }
        }

        public static class TruckEntries
        {
            extension(Truck)
            {
                public static Task<Truck> Create(Truck.CreateRequest request, CancellationToken cancellationToken) => null!;
                [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
                public static Task<Truck> Update(Guid id, Truck.UpdateRequest request, CancellationToken cancellationToken = default) => null!;
                public static Task<Truck> Update(Guid id, RowVersion version, Truck.UpdateRequest request, CancellationToken cancellationToken = default) => null!;
                public static Task<Truck> Update(Truck truck, Truck.UpdateRequest request, CancellationToken cancellationToken = default) => null!;
                public static Task<Truck> Update(Guid id, Action<Truck> apply, RowVersion? version = null, CancellationToken cancellationToken = default) => null!;
            }
        }

        public static class UserEntries
        {
            extension(User)
            {
                public static Task<User> Create(User.CreateRequest request, CancellationToken cancellationToken = default) => null!;
                public static Task<User> Update(Guid id, User.UpdateRequest request, CancellationToken cancellationToken = default) => null!;
                public static Task<User> Update(Guid id, RowVersion version, User.UpdateRequest request, CancellationToken cancellationToken = default) => null!;
            }
        }

        public static class Page
        {
            public static async Task Run(
                Guid id, RowVersion version, Truck truck, Plate plate, Plate? spare, Size size, List<WheelRow> held, decimal[] bars, Guid[] ids,
                Truck.CreateRequest request, CancellationToken ct)
            {
                {{body}}
            }
        }
        """;
}
