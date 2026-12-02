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
}
