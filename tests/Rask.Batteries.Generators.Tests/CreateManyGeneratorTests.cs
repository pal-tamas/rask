namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     The many form of a create: <c>X.Create(IEnumerable&lt;TRow&gt;)</c> beside every create made of one draft — the
///     generated request, a draft of the app's own — which hands each row to the opener. The retired <c>X.New(…)</c> is gone.
/// </summary>
public class CreateManyGeneratorTests
{
    private const string Many = "public static global::System.Threading.Tasks.Task<global::System.Collections.Generic.IReadOnlyList<global::Fleet.Truck>> ";

    [Fact]
    public void Every_opener_of_the_generated_request_takes_many_and_hands_each_to_itself()
    {
        var run = Run("""
            public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r, before: t => t.Note = "new");
            public static Task<Truck> Launch(CreateRequest r) => Create<Truck>(r);
            """);

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        foreach (var name in new[] { "Create", "Launch" })
        {
            Assert.Contains(
                Many + name + "(global::System.Collections.Generic.IEnumerable<global::Fleet.Truck.CreateRequest> rows, global::System.Threading.CancellationToken cancellationToken = default) =>",
                generated, StringComparison.Ordinal);
            Assert.Contains(
                $"global::Rask.Data.GeneratedDrafts.OpenMany<global::Fleet.Truck, global::Fleet.Truck.CreateRequest>(\"{name}\", rows, static __row => global::Fleet.Truck.{name}(__row), cancellationToken);",
                generated, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(" New(", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static Task<Truck> Create(FromFile r) => Create<Truck>(r);")]
    [InlineData("public static Task<Truck> Create(FromFile r) => Create<Truck>(r, before: async t => await Task.Yield());")]
    [InlineData("public static Task<Truck> Create(FromFile r) => Create<Truck>(async () => { await Task.Yield(); return new Truck { Plate = r.Plate }; });")]
    [InlineData("public static Task<Truck> Create(FromFile r, bool spare = false) => Create<Truck>(r);")]
    [InlineData("public static async Task<Truck> Create(FromFile r) { var t = await Create<Truck>(r); return t; }")]
    public void A_draft_of_the_apps_own_takes_many_however_its_opener_is_written(string opener)
    {
        var run = Run(opener, """
            Truck one = await Truck.Create(new Truck.FromFile("a", 2));
            IReadOnlyList<Truck> array = await Truck.Create(new[] { new Truck.FromFile("a", 2) });
            IReadOnlyList<Truck> list = await Truck.Create(new List<Truck.FromFile>(), ct);
            IReadOnlyList<Truck> written = await Truck.Create([new Truck.FromFile("a", 2)]);
            IReadOnlyList<Truck> query = await Truck.Create(new[] { "a" }.Select(p => new Truck.FromFile(p, 2)));
            Truck single = await Truck.Create(null!);
            """);

        Assert.Empty(run.GeneratedCompileErrors());
    }

    // The generated request, with the app's half of it, and one the app wrote itself under that name.
    [Theory]
    [InlineData("")]
    [InlineData("public sealed partial class CreateRequest { public bool Checked => Plate.Length > 0; }")]
    [InlineData("public sealed class CreateRequest { public string Plate { get; set; } = \"\"; public int Axles { get; set; } }")]
    public void An_opener_that_builds_from_the_request_by_hand_takes_many_of_it(string own)
    {
        var run = Run("public static Task<Truck> Create(CreateRequest r) => Create<Truck>(async () => { await Task.Yield(); return new Truck { Plate = r.Plate }; });" + own, """
            Truck one = await Truck.Create(new Truck.CreateRequest { Plate = "a" });
            IReadOnlyList<Truck> many = await Truck.Create([new Truck.CreateRequest { Plate = "a" }]);
            """);

        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void The_request_and_a_draft_side_by_side_each_take_many_of_their_own()
    {
        var run = Run("""
            public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r);
            public static Task<Truck> Create(FromFile r) => Create<Truck>(r);
            """, """
            IReadOnlyList<Truck> requested = await Truck.Create(new List<Truck.CreateRequest> { new() { Plate = "a" } });
            IReadOnlyList<Truck> loaded = await Truck.Create(new List<Truck.FromFile>());
            IReadOnlyList<Truck> written = await Truck.Create([new Truck.CreateRequest { Plate = "a" }]);
            Truck cancelled = await Truck.Create(new Truck.CreateRequest { Plate = "a", Axles = 2 }, CancellationToken.None);
            Func<Truck.FromFile, Task<Truck>> single = Truck.Create;
            Func<IEnumerable<Truck.FromFile>, CancellationToken, Task<IReadOnlyList<Truck>>> many = Truck.Create;
            """);

        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void The_request_generated_for_a_hand_built_opener_takes_many_and_its_values_do_not()
    {
        var run = Run("public static Task<Truck> Create(string plate, int axles) => Create<Truck>(() => new Truck { Plate = plate });", """
            IReadOnlyList<Truck> made = await Truck.Create([new Truck.CreateRequest { Plate = "a", Axles = 2 }]);
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("OpenMany", run.GeneratedSource("Fleet.Truck.Operations"), StringComparison.Ordinal);
        Assert.Contains("OpenMany<global::Fleet.Truck, global::Fleet.Truck.CreateRequest>", run.GeneratedSource("Fleet.Truck.OperationForms"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static Task<Truck> Create(string plate) => Create<Truck>(() => new Truck { Plate = plate });")]
    [InlineData("public static Task<Truck> Create(Depot depot) => Create<Truck>(() => new Truck { Plate = depot.Name });")]
    [InlineData("public static Task<Truck> Create(FromFile r, int hours) => Create<Truck>(r);")]
    [InlineData("public static Task<Truck> Create(IReadOnlyList<FromFile> r) => Create<Truck>(() => new Truck { Plate = r[0].Plate });")]
    public void A_create_of_a_value_of_another_aggregate_of_several_parameters_or_of_a_list_takes_no_many(string opener)
    {
        var run = Run(opener);

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.DoesNotContain("OpenMany", generated, StringComparison.Ordinal);
    }

    // A list means what the aggregate's own Create makes of it, whatever kind of list it takes.
    [Theory]
    [InlineData("IEnumerable<FromFile>")]
    [InlineData("List<FromFile>")]
    [InlineData("FromFile[]")]
    public void None_is_generated_beside_a_create_of_the_aggregates_own_that_takes_a_list_of_that_draft(string list)
    {
        var run = Run($$"""
            public static Task<Truck> Create(FromFile r) => Create<Truck>(r);
            public static Task<Truck> Create({{list}} rows) => Create<Truck>(() => new Truck { Plate = "one of many" });
            """, "Truck one = await Truck.Create(new Truck.FromFile[0]" + (list.StartsWith("List", StringComparison.Ordinal) ? ".ToList()" : "") + ");");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("OpenMany<global::Fleet.Truck, global::Fleet.Truck.FromFile>", run.GeneratedSource("Fleet.Truck.Operations"), StringComparison.Ordinal);
    }

    [Fact]
    public void None_is_generated_beside_the_aggregates_own_create_of_a_list_of_its_requests()
    {
        var run = Run("""
            public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r);
            public static Task<Truck> Create(IReadOnlyList<CreateRequest> rows) => Create<Truck>(() => new Truck { Plate = rows[0].Plate });
            """);

        Assert.DoesNotContain("OpenMany<global::Fleet.Truck, global::Fleet.Truck.CreateRequest>(\"Create\", rows, static __row => global::Fleet.Truck.Create(__row)",
            run.GeneratedSource("Fleet.Truck.Operations"), StringComparison.Ordinal);
    }

    [Fact]
    public void Every_step_takes_the_ids_of_many_as_it_takes_the_id_of_one()
    {
        var run = Run("""
            public void Park(Guid depot, string? bay = null) => Note = bay;
            public Truck Wash() { Note = "clean"; return this; }
            """, """
            var ids = new List<Guid>();
            await Truck.Park(ids, Guid.Empty);
            await Truck.Park([Guid.Empty], Guid.Empty, "b", ct);
            await Truck.Park(Guid.Empty, Guid.Empty);
            IReadOnlyList<Truck> washed = await Truck.Wash(ids.Where(id => id != Guid.Empty));
            Truck one = await Truck.Wash(Guid.Empty);
            """);

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "public static global::System.Threading.Tasks.Task Park(global::System.Collections.Generic.IEnumerable<global::System.Guid> ids, global::System.Guid depot, string? bay = default, global::System.Threading.CancellationToken cancellationToken = default) =>",
            generated, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Data.GeneratedOperations.RunMany<global::Fleet.Truck, global::System.Guid>(\"Park\", ", generated, StringComparison.Ordinal);
        Assert.Contains(Many + "Wash(global::System.Collections.Generic.IEnumerable<global::System.Guid> ids, ", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_opened_delete_archive_and_restore_take_the_ids_of_many()
    {
        var run = Run("""
            public Rask.Values.Moment? ArchivedAt { get; }
            public new void Delete() => base.Delete();
            public new void Archive() => base.Archive();
            public new void Restore() => base.Restore();
            """, """
            var ids = new List<Guid>();
            await Truck.Delete(ids);
            await Truck.Delete([Guid.Empty], ct);
            await Truck.Delete(Guid.Empty);
            await Truck.Archive(ids);
            await Truck.Restore(ids.Where(id => id != Guid.Empty), ct);
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "global::Rask.Data.GeneratedOperations.RemoveMany<global::Fleet.Truck, global::System.Guid>(\"Delete\", ",
            run.GeneratedSource("Fleet.Truck.Operations"), StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_that_opens_no_delete_has_none_over_many()
    {
        var run = Run("public void Park(string bay) => Note = bay;");

        Assert.DoesNotContain("RemoveMany", run.GeneratedSource("Fleet.Truck.Operations"), StringComparison.Ordinal);
    }

    [Fact]
    public void None_is_generated_beside_the_aggregates_own_method_over_a_list_of_its_ids()
    {
        var run = Run("""
            public void Park(string bay) => Note = bay;
            public static Task Park(IReadOnlyList<Guid> ids) => Task.CompletedTask;
            """);

        Assert.DoesNotContain("RunMany", run.GeneratedSource("Fleet.Truck.Operations"), StringComparison.Ordinal);
    }

    private static GeneratorRun Run(string openers, string body = "") =>
        GeneratorHarness.Run($$"""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Threading;
            using System.Threading.Tasks;
            using Rask.Data;

            namespace Fleet
            {
                public sealed class Depot : Aggregate<Guid>
                {
                    private Depot() { }
                    public string Name { get; private set; } = "";
                }

                public sealed partial class Truck : Aggregate<Guid>
                {
                    private Truck() { }
                    public string? Note { get; private set; }
                    public string Plate { get; private set; } = "";
                    public int Axles { get; private set; }

                    public sealed record FromFile(string Plate, int Axles);

                    {{openers}}
                }

                public static class Loader
                {
                    public static async Task Run(CancellationToken ct)
                    {
                        {{body}}
                        await Task.Yield();
                    }
                }
            }
            """,
            [new OperationGenerator(), new BelongsToGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");
}
