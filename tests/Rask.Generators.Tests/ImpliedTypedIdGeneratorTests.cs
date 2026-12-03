using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Rask.Generators.Tests;

/// <summary>
///     An entity that names a key nobody declared — <c>Vehicle : Aggregate&lt;VehicleId&gt;</c> and no <c>VehicleId</c> —
///     gets the id from TypedIdGenerator: <c>VehicleId(Guid Value)</c> in the entity's namespace, completed as a declared one is.
/// </summary>
public class ImpliedTypedIdGeneratorTests
{
    [Fact]
    public void A_key_nobody_declared_is_generated_as_a_Guid_id_in_the_entitys_namespace()
    {
        var src = """
                  using Rask.Data;
                  namespace Fleet;
                  public sealed class Vehicle : Aggregate<VehicleId>
                  {
                      public static VehicleId Next() => VehicleId.Create();
                      public static bool Read(string text, out VehicleId id) => VehicleId.TryParse(text, out id);
                  }
                  """;

        var run = GeneratorDriverFixture.Run([("Vehicle.cs", src)], [new TypedIdGenerator()]);

        var generated = run.GeneratedSource("Fleet.VehicleId.TypedId.g.cs");
        Assert.Contains("public readonly partial record struct VehicleId(global::System.Guid Value);", generated, StringComparison.Ordinal);
        Assert.Contains("public static VehicleId Create() => new(global::Rask.Uuid.Create());", generated, StringComparison.Ordinal);
        Assert.Contains("global using VehicleId = global::Fleet.VehicleId;", run.GeneratedSource("Rask.ImpliedTypedIds.g.cs"), StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_declared_int_id_wins_and_nothing_is_generated_beside_it()
    {
        var src = """
                  using Rask.Data;
                  namespace Fleet;
                  /// <summary>The vehicle's number in the old system.</summary>
                  public readonly partial record struct VehicleId(int Value);
                  public sealed class Vehicle : Aggregate<VehicleId>;
                  """;

        var run = GeneratorDriverFixture.Run([("Vehicle.cs", src)], [new TypedIdGenerator()]);

        Assert.DoesNotContain("(global::System.Guid Value)", run.GeneratedSource("Fleet.VehicleId.TypedId.g.cs"), StringComparison.Ordinal);
        Assert.False(run.HasGeneratedSource("Rask.ImpliedTypedIds.g.cs"));
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void Ids_of_aggregates_and_children_in_nested_namespaces_are_each_generated_where_their_entity_lives()
    {
        var src = """
                  using Rask.Data;
                  namespace Shop.Sales.Orders
                  {
                      public sealed class Order : Aggregate<OrderId>
                      {
                          public HasMany<OrderLine> Lines { get; } = [];
                      }

                      public sealed class OrderLine : Entity<OrderLineId>;
                  }

                  namespace Shop.Fleet
                  {
                      internal sealed class Vehicle : Aggregate<VehicleId>;
                  }

                  namespace Shop.Reports
                  {
                      public static class Lookups
                      {
                          public static OrderId Latest(OrderId a, OrderId b) => a > b ? a : b;
                      }
                  }
                  """;

        var run = GeneratorDriverFixture.Run([("Shop.cs", src)], [new TypedIdGenerator()]);

        Assert.Contains("public readonly partial record struct OrderId(", run.GeneratedSource("Shop.Sales.Orders.OrderId.TypedId.g.cs"), StringComparison.Ordinal);
        Assert.Contains("public readonly partial record struct OrderLineId(", run.GeneratedSource("Shop.Sales.Orders.OrderLineId.TypedId.g.cs"), StringComparison.Ordinal);
        Assert.Contains("internal readonly partial record struct VehicleId(", run.GeneratedSource("Shop.Fleet.VehicleId.TypedId.g.cs"), StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void An_id_named_through_a_generic_base_is_generated_once_where_the_name_is_written()
    {
        var src = """
                  using Rask.Data;
                  namespace Fleet.Shared
                  {
                      public abstract class Audited<TId> : Aggregate<TId>;
                  }

                  namespace Fleet.Garage
                  {
                      public abstract class VehicleBase : Fleet.Shared.Audited<VehicleId>;
                  }

                  namespace Fleet.Garage.Trucks
                  {
                      public sealed class Truck : Fleet.Garage.VehicleBase;
                  }
                  """;

        var run = GeneratorDriverFixture.Run([("Fleet.cs", src)], [new TypedIdGenerator()]);

        Assert.Single(run.RunResult.Results.SelectMany(static r => r.GeneratedSources),
            static s => s.HintName.EndsWith("VehicleId.TypedId.g.cs", StringComparison.Ordinal));
        Assert.True(run.HasGeneratedSource("Fleet.Garage.VehicleId.TypedId.g.cs"));
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void Two_namespaces_naming_the_same_id_each_get_one_and_neither_is_aliased()
    {
        var src = """
                  using Rask.Data;
                  namespace Shop.Stock { public sealed class Item : Aggregate<ItemId>; }
                  namespace Shop.Wishes { public sealed class Item : Aggregate<ItemId>; }
                  """;

        var run = GeneratorDriverFixture.Run([("Shop.cs", src)], [new TypedIdGenerator()]);

        Assert.True(run.HasGeneratedSource("Shop.Stock.ItemId.TypedId.g.cs"));
        Assert.True(run.HasGeneratedSource("Shop.Wishes.ItemId.TypedId.g.cs"));
        Assert.False(run.HasGeneratedSource("Rask.ImpliedTypedIds.g.cs"));
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_route_param_of_an_implied_id_binds_as_the_Guid_it_holds()
    {
        var src = """
                  using Rask.Core;
                  using Rask.Core.Routing;
                  using Rask.Data;
                  namespace Fleet.Garage
                  {
                      public sealed class Vehicle : Aggregate<VehicleId>;
                  }

                  namespace Fleet.Pages
                  {
                      [Route("/vehicles/{id:guid}")]
                      public sealed class VehiclePage : Component
                      {
                          [RouteParam] public VehicleId Id { get; set; }
                          [QueryParam] public VehicleId? Spare { get; set; }
                          protected override Component? Render() => this;
                      }
                  }
                  """;

        var run = GeneratorDriverFixture.Run([("Fleet.cs", src)], [new RoutesGenerator(), new TypedIdGenerator()]);

        Assert.DoesNotContain(run.Diagnostics, static d => d.Severity >= Microsoft.CodeAnalysis.DiagnosticSeverity.Warning);
        Assert.Contains("RegisterParsable<global::Fleet.Garage.VehicleId>()", run.GeneratedSource("__RaskRoutesRegistry.g.cs"), StringComparison.Ordinal);
        Assert.Contains("VehiclePage(global::Fleet.Garage.VehicleId Id", run.GeneratedSource("Routes.g.cs"), StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void An_app_alias_naming_an_ids_full_name_still_gets_the_id_and_no_second_alias()
    {
        var aliases = """
                      global using StationId = Fleet.Stations.StationId;
                      global using TrailerId = Fleet.Trailers.TrailerId;
                      """;
        var src = """
                  using Rask.Core;
                  using Rask.Core.Routing;
                  using Rask.Data;
                  namespace Fleet.Stations
                  {
                      public sealed class Station : Aggregate<StationId>
                      {
                          public static StationId Next() => StationId.Create();
                      }
                  }

                  namespace Fleet.Trailers
                  {
                      public sealed class Trailer : Aggregate<TrailerId>;
                  }

                  namespace Fleet.Garage
                  {
                      public sealed class Vehicle : Aggregate<VehicleId>;
                  }

                  namespace Fleet.Pages
                  {
                      [Route("/stations/{id:guid}")]
                      public sealed class StationPage : Component
                      {
                          [RouteParam] public StationId Id { get; set; }
                          [QueryParam] public TrailerId? Trailer { get; set; }
                          protected override Component? Render() => this;
                      }
                  }
                  """;

        var run = GeneratorDriverFixture.Run([("TypedIds.cs", aliases), ("Fleet.cs", src)], [new RoutesGenerator(), new TypedIdGenerator()]);

        var errors = run.GeneratedCompileErrors();
        Assert.True(errors.Count == 0, string.Join('\n', errors.Take(20)));
        Assert.DoesNotContain(run.Diagnostics, static d => d.Severity >= Microsoft.CodeAnalysis.DiagnosticSeverity.Warning);
        Assert.Contains("public readonly partial record struct StationId(global::System.Guid Value);",
            run.GeneratedSource("Fleet.Stations.StationId.TypedId.g.cs"), StringComparison.Ordinal);
        Assert.True(run.HasGeneratedSource("Fleet.Trailers.TrailerId.TypedId.g.cs"));
        var generatedAliases = run.GeneratedSource("Rask.ImpliedTypedIds.g.cs");
        Assert.Contains("global using VehicleId = global::Fleet.Garage.VehicleId;", generatedAliases, StringComparison.Ordinal);
        Assert.DoesNotContain("StationId", generatedAliases, StringComparison.Ordinal);
        Assert.DoesNotContain("TrailerId", generatedAliases, StringComparison.Ordinal);
        Assert.Contains("RegisterParsable<global::Fleet.Stations.StationId>()", run.GeneratedSource("__RaskRoutesRegistry.g.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_qualified_by_hand_places_the_id_in_the_namespace_it_names()
    {
        var src = """
                  using Rask.Data;
                  namespace Fleet.Ids { public static class Marker; }
                  namespace Fleet.Garage
                  {
                      public sealed class Vehicle : Aggregate<Fleet.Ids.VehicleId>
                      {
                          public static Fleet.Ids.VehicleId Next() => Fleet.Ids.VehicleId.Create();
                      }
                  }
                  """;

        var run = GeneratorDriverFixture.Run([("Vehicle.cs", src)], [new TypedIdGenerator()]);

        Assert.True(run.HasGeneratedSource("Fleet.Ids.VehicleId.TypedId.g.cs"));
        Assert.False(run.HasGeneratedSource("Fleet.Garage.VehicleId.TypedId.g.cs"));
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_route_param_and_nullable_props_of_an_implied_id_build_into_steps_of_the_struct_it_is()
    {
        var src = """
                  using Rask.Core;
                  using Rask.Core.Routing;
                  using Rask.Data;
                  namespace Fleet.Garage
                  {
                      public sealed class Vehicle : Aggregate<VehicleId>;

                      [Route("/vehicles/{id:guid}/edit")]
                      public sealed partial class EditVehiclePage : Component
                      {
                          [RouteParam] public VehicleId Id { get; set; }
                          protected override Component? Render() => null;
                      }

                      public sealed partial class VehicleForm : Component
                      {
                          public VehicleId? Id { get; set; }
                          public VehicleId? VehicleId { get; set; }
                          public string? Heading { get; set; }
                          public Callback OnDone { get; set; }
                          protected override Component? Render() => null;
                      }
                  }
                  """;

        var run = GeneratorDriverFixture.Run([("Fleet.cs", src)], [new ComponentFactoryGenerator(), new RoutesGenerator(), new TypedIdGenerator()]);

        var errors = run.GeneratedCompileErrors();
        Assert.True(errors.Count == 0, string.Join('\n', errors.Take(20)));
        Assert.DoesNotContain("Id = null!", run.GeneratedSource("RaskBuilderSetters"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_project_referencing_one_with_implied_ids_names_its_public_ones_bare()
    {
        var library = CompiledWithIds("""
                                      using Rask.Data;
                                      namespace Fleet.Garage
                                      {
                                          public sealed class Vehicle : Aggregate<VehicleId>;
                                          internal sealed class Shed : Aggregate<ShedId>;
                                      }
                                      """);
        var tests = CSharpSyntaxTree.ParseText("""
                                               namespace Fleet.Tests;
                                               public static class Given
                                               {
                                                   public static VehicleId Vehicle() => VehicleId.Create();
                                               }
                                               """, new CSharpParseOptions(LanguageVersion.Latest), path: "Given.cs", cancellationToken: TestContext.Current.CancellationToken);
        var compilation = CSharpCompilation.Create(
            "Fleet.Tests", [tests], GeneratorDriverFixture.BuildReferences().Add(library),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var run = new GeneratorRun(
            CSharpGeneratorDriver.Create(new TypedIdGenerator()).WithUpdatedParseOptions(new CSharpParseOptions(LanguageVersion.Latest))
                .RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult(),
            compilation);

        var errors = run.GeneratedCompileErrors();
        Assert.True(errors.Count == 0, string.Join('\n', errors.Take(20)));
        var aliases = run.GeneratedSource("Rask.ReferencedImpliedTypedIds.g.cs");
        Assert.Contains("global using VehicleId = global::Fleet.Garage.VehicleId;", aliases, StringComparison.Ordinal);
        Assert.DoesNotContain("ShedId", aliases, StringComparison.Ordinal);
    }

    // The library as its own build leaves it: its sources and what TypedIdGenerator added, compiled.
    private static MetadataReference CompiledWithIds(string source)
    {
        var compilation = CSharpCompilation.Create(
            "Fleet", [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest), path: "Fleet.cs", cancellationToken: TestContext.Current.CancellationToken)],
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        CSharpGeneratorDriver.Create(new TypedIdGenerator()).WithUpdatedParseOptions(new CSharpParseOptions(LanguageVersion.Latest))
            .RunGeneratorsAndUpdateCompilation(compilation, out var built, out _, TestContext.Current.CancellationToken);

        using var stream = new MemoryStream();
        var emit = built.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
        return MetadataReference.CreateFromImage(stream.ToArray());
    }
}
