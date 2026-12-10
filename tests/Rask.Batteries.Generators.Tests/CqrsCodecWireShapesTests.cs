using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Tests;

// What a frozen call may carry: every value object of Rask.Values, an aggregate's data face with the refusals nested in
// it, a read face whose navigations loop back, a plain class with setters — and never a secret.
public class CqrsCodecWireShapesTests
{
    private const string Values = """
        using Rask.Cqrs;
        using Rask.Data;
        using Rask.Values;

        namespace Fleet.Contracts
        {
            public interface IUnique;

            public interface IExclusive;

            public sealed partial record Contact(string Value) : Email(Value);

            public sealed partial record Site(string Value) : Url(Value);

            public sealed partial record Note(string Value) : Multiline(Value);

            public sealed partial record Pieces(long Value) : Integer(Value, Min: 0);

            public sealed partial record DueOn(System.DateOnly Value) : Day(Value);

            public sealed partial record Plate(string Value) : Text(Value, MaxLength: 10), IUnique;

            public sealed partial record Refund : DateRange, IExclusive;

            public sealed class Driver
            {
                public string Name { get; set; } = "";

                public int Age { get; init; }
            }

            public sealed record Quote(
                Money Price,
                Money? Discount,
                Pricing Total,
                Currency Currency,
                Country Country,
                DateRange Period,
                Contact Contact,
                Site Site,
                Note Note,
                Pieces Pieces,
                DueOn Due,
                Plate Plate,
                Refund Refund,
                Driver Driver) : ICommand;
        }
        """;

    private static readonly Dictionary<string, string> Options = new() { ["build_property.RaskCqrsCodec"] = "true" };

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new ValueObjectFactoryGenerator(), new CqrsCodecGenerator()],
            Options,
            "Rask.Cqrs", "Rask.Cqrs.TestTransport", "Rask.Data", "Rask.Wire", "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void A_message_of_every_kind_of_value_object_has_a_codec_that_compiles()
    {
        var run = Run(Values);

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id is "RASK053" or "RASK346");
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_currency_and_a_country_travel_as_their_code_and_are_made_again_through_Of()
    {
        var codec = Run(Values).GeneratedSource("__RaskCqrsCodecs");

        Assert.Contains("global::Rask.Values.Currency.Of(held)", codec, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Values.Country.Of(held)", codec, StringComparison.Ordinal);
        Assert.Contains("value.Code", codec, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pricing_travels_as_its_four_amounts_and_is_restored_from_them()
    {
        var codec = Run(Values).GeneratedSource("__RaskCqrsCodecs");

        Assert.Contains("global::Rask.Values.Pricing.Restore(v_Gross, v_Net, v_GrossUnit, v_NetUnit)", codec, StringComparison.Ordinal);
        Assert.DoesNotContain("v_Vat", codec, StringComparison.Ordinal);
    }

    [Fact]
    public void A_plain_date_range_is_made_through_its_constructor_since_only_a_derived_range_has_a_Create()
    {
        var codec = Run(Values).GeneratedSource("__RaskCqrsCodecs");

        Assert.Contains("new global::Rask.Values.DateRange(v_From, v_To)", codec, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_object_marked_unique_or_exclusive_travels_as_the_value_object_it_is()
    {
        var run = Run(Values);

        var codec = run.GeneratedSource("__RaskCqrsCodecs");

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK053");
        Assert.Contains("global::Fleet.Contracts.Plate.Create(held)", codec, StringComparison.Ordinal);
        Assert.Contains("global::Fleet.Contracts.Refund.Create(v_From, v_To)", codec, StringComparison.Ordinal);
    }

    [Fact]
    public void A_secret_in_a_message_is_RASK346_naming_the_member()
    {
        var run = Run("""
            using Rask.Cqrs;
            using Rask.Values;

            namespace Fleet.Contracts
            {
                public sealed partial record ApiKey(string Value) : Text(Value, MaxLength: 100);

                public sealed record Rotate(Secret<ApiKey> Key) : ICommand;
            }
            """);

        var refused = Assert.Single(run.Diagnostics, static d => d.Id == "RASK346");

        Assert.Contains("'Key'", refused.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("Secret<T>", refused.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK053");
    }

    private const string Passwords = """
        using Rask.Cqrs;
        using Rask.Values;

        namespace Fleet.Contracts
        {
            public sealed partial record SignInPassword(string Value) : Password(Value, MinLength: 8);

            public sealed record Credentials(System.Collections.Generic.List<SignInPassword> Tries);

            public sealed record SignIn(string Email, Credentials Credentials) : ICommand;

            public sealed record Check(SignInPassword Password) : IQuery<bool>;
        """;

    [Fact]
    public void A_password_may_come_in_as_a_command_or_query_argument_however_deep()
    {
        var run = Run(Passwords + "\n}");

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id is "RASK053" or "RASK346");
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_password_in_a_result_is_RASK346()
    {
        var run = Run(Passwords + "\n    public sealed record Echo(int Id) : IQuery<Credentials>;\n}");

        var refused = Assert.Single(run.Diagnostics, static d => d.Id == "RASK346");

        Assert.Contains("its result type", refused.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("Password", refused.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_password_in_an_event_is_RASK346()
    {
        var run = Run(Passwords + "\n    public sealed record Changed(SignInPassword Password) : IEvent;\n}");

        var refused = Assert.Single(run.Diagnostics, static d => d.Id == "RASK346");

        Assert.Contains("its event 'Changed'", refused.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_secret_in_a_result_is_RASK346_naming_the_result()
    {
        var run = Run("""
            using Rask.Cqrs;
            using Rask.Values;

            namespace Fleet.Contracts
            {
                public sealed partial record ApiKey(string Value) : Text(Value, MaxLength: 100);

                public sealed record GetKey(int Id) : IQuery<Secret<ApiKey>>;
            }
            """);

        var refused = Assert.Single(run.Diagnostics, static d => d.Id == "RASK346");

        Assert.Contains("its result type", refused.GetMessage(), StringComparison.Ordinal);
    }

    private const string Entities = """
        using System;
        using System.Collections.Generic;
        using Rask;
        using Rask.Cqrs;
        using Rask.Data;
        using Rask.Values;

        namespace Shop
        {
            public sealed partial record Label(string Value) : Text(Value, MaxLength: 100);

            public sealed class Product : Aggregate<Guid>, IVersioned
            {
                private Product() { }

                public Label Name { get; private set; } = null!;

                public Money Price { get; private set; } = null!;

                public string? Notes { get; private set; }

                public Secret<Label>? Key { get; private set; }

                public string Computed => Name.Value;

                public IReadOnlyCollection<ProductLine> Lines => _lines;

                private readonly List<ProductLine> _lines = [];

                public sealed class NameTaken : Conflict
                {
                    public NameTaken(string name) => Name = name;

                    public string Name { get; }

                    public override string Sentence => "taken";
                }

                public sealed class Closed : Conflict
                {
                    public override string Sentence => "closed";
                }

                public sealed class Hidden(string reason) : Conflict
                {
                    public override string Sentence => reason;
                }
            }

            public sealed class ProductLine : Entity<Guid>
            {
                private ProductLine() { }

                public int Quantity { get; private set; }
            }

            public sealed record GetProduct(Guid Id) : IQuery<Product>;
        }
        """;

    private static GeneratorRun RunFaces(string source) =>
        GeneratorHarness.Run(
            source,
            [new ValueObjectFactoryGenerator(), new CqrsCodecGenerator()],
            Options,
            "Rask.Cqrs", "Rask.Cqrs.TestTransport", "Rask.Data", "Rask.Wire", "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void An_aggregate_in_a_result_travels_as_its_data_face_and_compiles()
    {
        var run = RunFaces(Entities);

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id is "RASK053" or "RASK346" or "RASK347");
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_data_face_carries_the_id_the_version_and_what_is_stored_but_no_secret_and_no_computed_member()
    {
        var codec = RunFaces(Entities).GeneratedSource("__RaskCqrsCodecs");

        Assert.Contains("value.Id", codec, StringComparison.Ordinal);
        Assert.Contains("value.Version", codec, StringComparison.Ordinal);
        Assert.Contains("value.Name", codec, StringComparison.Ordinal);
        Assert.Contains("value.Price", codec, StringComparison.Ordinal);
        Assert.Contains("value.Lines", codec, StringComparison.Ordinal);
        Assert.Contains("value.Quantity", codec, StringComparison.Ordinal);
        Assert.Contains("value.Amount", codec, StringComparison.Ordinal);
        Assert.DoesNotContain("value.Key", codec, StringComparison.Ordinal);
        Assert.DoesNotContain("value.Computed", codec, StringComparison.Ordinal);
    }

    [Fact]
    public void A_data_face_is_written_and_never_read_by_the_aggregate_that_has_no_public_way_in()
    {
        var codec = RunFaces(Entities).GeneratedSource("__RaskCqrsCodecs");

        Assert.Contains("is an aggregate's data face", codec, StringComparison.Ordinal);
        Assert.Contains("NotSupportedException", codec, StringComparison.Ordinal);
    }

    [Fact]
    public void The_refusals_nested_in_an_aggregate_that_can_be_built_from_their_data_travel_with_its_face()
    {
        var codec = RunFaces(Entities).GeneratedSource("__RaskCqrsCodecs");

        Assert.Contains("new global::Shop.Product.NameTaken(v_Name)", codec, StringComparison.Ordinal);
        Assert.Contains("new global::Shop.Product.Closed", codec, StringComparison.Ordinal);
        Assert.DoesNotContain("Product.Hidden", codec, StringComparison.Ordinal);
    }

    private const string Faces = """
        using System.Collections.Generic;
        using Rask.Cqrs;
        using Rask.Data;

        namespace Shop.Contracts
        {
            public sealed class CategoryRead : IReadModel
            {
                public int Id { get; init; }

                public string Name { get; init; } = "";

                public CategoryRead? Parent { get; init; }

                public List<ProductRead> Products { get; init; } = [];
            }

            public sealed class ProductRead : IReadModel
            {
                public int Id { get; init; }

                public string Title { get; init; } = "";

                public CategoryRead Category { get; init; } = null!;

                public IReadOnlyList<ProductRead> Related { get; init; } = [];
            }

            public sealed record ListProducts(int Page) : IQuery<List<ProductRead>>;
        }
        """;

    [Fact]
    public void A_read_face_whose_navigations_loop_back_is_cut_where_it_would_repeat_instead_of_refused()
    {
        var run = RunFaces(Faces);

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK053");
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_navigation_to_a_row_already_being_written_is_left_out_of_the_wire()
    {
        var codec = RunFaces(Faces).GeneratedSource("__RaskCqrsCodecs");

        Assert.Contains("value.Category", codec, StringComparison.Ordinal);
        Assert.DoesNotContain("value.Products", codec, StringComparison.Ordinal);
        Assert.DoesNotContain("value.Parent", codec, StringComparison.Ordinal);
        Assert.DoesNotContain("value.Related", codec, StringComparison.Ordinal);
    }

    [Fact]
    public void A_plain_class_that_refers_back_to_itself_is_still_refused_as_a_cycle()
    {
        var run = Run("""
            using Rask.Cqrs;

            namespace Fleet.Contracts
            {
                public sealed class Node
                {
                    public Node? Next { get; set; }
                }

                public sealed record Chain(Node Head) : ICommand;
            }
            """);

        var refused = Assert.Single(run.Diagnostics, static d => d.Id == "RASK053");

        Assert.Contains("refers back to itself", refused.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_member_of_a_data_face_the_wire_cannot_carry_is_RASK347_naming_it_and_why()
    {
        var run = RunFaces(Entities.Replace(
            "public string? Notes { get; private set; }",
            "public string? Notes { get; private set; }\n\n                public object? Extra { get; private set; }",
            StringComparison.Ordinal));

        var warning = Assert.Single(run.Diagnostics, static d => d.Id == "RASK347");

        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Contains("Product.Extra", warning.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'object' has no shape", warning.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK053");
    }

    [Fact]
    public void A_secret_in_a_data_face_is_left_off_silently_as_it_is_excluded_by_design()
    {
        var run = RunFaces(Entities);

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK347");
    }

    [Fact]
    public void A_read_face_generated_in_the_contracts_own_project_says_where_to_declare_the_contract()
    {
        var run = RunFaces(Entities.Replace(
            "public sealed record GetProduct(Guid Id) : IQuery<Product>;",
            "public sealed record ListProducts(int Page) : IQuery<List<ProductRead>>;",
            StringComparison.Ordinal));

        var refused = Assert.Single(run.Diagnostics, static d => d.Id == "RASK053");

        Assert.Contains("read face Rask generates for 'Product'", refused.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("a project this one references", refused.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_off_thread_message_holding_a_secret_is_RASK346_not_RASK123()
    {
        var run = Run("""
            using Rask.Cqrs;
            using Rask.Values;

            namespace Fleet.Contracts
            {
                public sealed partial record ApiKey(string Value) : Text(Value, MaxLength: 100);

                [OffThread]
                public sealed record Sign(Secret<ApiKey> Key) : ICommand;
            }
            """);

        var refused = Assert.Single(run.Diagnostics, static d => d.Id == "RASK346");

        Assert.Contains("'Key'", refused.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK123");
    }

    [Theory]
    [InlineData("PasswordHash", "a stored hash")]
    [InlineData("SecretToken", "a stored hash")]
    public void A_stored_hash_is_RASK346_in_a_message_and_in_a_result(string type, string said)
    {
        var run = GeneratorHarness.Run(
            $$"""
            using Rask.Auth;
            using Rask.Cqrs;

            namespace Fleet.Contracts
            {
                public sealed record Store(int Id, {{type}} Hash) : ICommand;

                public sealed record Load(int Id) : IQuery<{{type}}>;
            }
            """,
            [new ValueObjectFactoryGenerator(), new CqrsCodecGenerator()],
            Options,
            "Rask.Cqrs", "Rask.Cqrs.TestTransport", "Rask.Data", "Rask.Wire", "Rask.Auth", "Microsoft.Extensions.DependencyInjection.Abstractions");

        var refused = run.Diagnostics.Where(static d => d.Id == "RASK346").ToList();

        Assert.Equal(2, refused.Count);
        Assert.All(refused, d => Assert.Contains(said, d.GetMessage(), StringComparison.Ordinal));
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK053");
    }

    [Fact]
    public void A_data_face_member_of_a_generic_rask_data_type_is_left_off_without_a_warning()
    {
        var run = RunFaces(Entities.Replace(
            "public string? Notes { get; private set; }",
            "public string? Notes { get; private set; }\n\n                public BelongsTo<Product>? Origin { get; private set; }",
            StringComparison.Ordinal));

        var codec = run.GeneratedSource("__RaskCqrsCodecs");

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id is "RASK053" or "RASK347");
        Assert.DoesNotContain("value.Origin", codec, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_member_an_off_thread_data_face_cannot_carry_is_still_RASK347()
    {
        var run = RunFaces(Entities.Replace(
            "public string? Notes { get; private set; }",
            "public string? Notes { get; private set; }\n\n                public object? Extra { get; private set; }",
            StringComparison.Ordinal).Replace(
            "public sealed record GetProduct(Guid Id) : IQuery<Product>;",
            "[OffThread]\n            public sealed record GetProduct(Guid Id) : IQuery<Product>;",
            StringComparison.Ordinal));

        var warning = Assert.Single(run.Diagnostics, static d => d.Id == "RASK347");

        Assert.Contains("Product.Extra", warning.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id is "RASK053" or "RASK123");
    }

    [Fact]
    public void A_tuple_of_two_to_seven_wire_capable_items_has_a_codec_that_compiles()
    {
        var run = Run("""
            using Rask.Cqrs;

            namespace Fleet.Contracts
            {
                public sealed record Leg((int, string) Pair, (int A, int B, int C, int D, int E, int F, int G) Seven) : ICommand;
            }
            """);

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK053");
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_tuple_with_an_item_the_wire_cannot_carry_names_the_item()
    {
        var run = Run("""
            using Rask.Cqrs;

            namespace Fleet.Contracts
            {
                public sealed record Leg((int, object) Pair) : ICommand;
            }
            """);

        var refused = Assert.Single(run.Diagnostics, static d => d.Id == "RASK053");

        Assert.Contains("'Item2'", refused.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_tuple_of_eight_nests_its_rest_and_has_no_wire_shape()
    {
        var run = Run("""
            using Rask.Cqrs;

            namespace Fleet.Contracts
            {
                public sealed record Leg((int, int, int, int, int, int, int, int) Eight) : ICommand;
            }
            """);

        Assert.Contains(run.Diagnostics, static d => d.Id == "RASK053");
    }

    [Fact]
    public void A_map_keyed_by_a_type_the_wire_cannot_carry_says_it_is_the_key()
    {
        var run = Run("""
            using Rask.Cqrs;

            namespace Fleet.Contracts
            {
                public sealed record Index(System.Collections.Generic.Dictionary<object, int> Entries) : ICommand;
            }
            """);

        var refused = Assert.Single(run.Diagnostics, static d => d.Id == "RASK053");

        Assert.Contains("has a key that", refused.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_tuple_and_a_map_keyed_by_a_tuple_are_members_of_a_data_face()
    {
        var run = RunFaces(Entities.Replace(
            "public string? Notes { get; private set; }",
            "public string? Notes { get; private set; }\n\n                public (int, int) Window { get; private set; }\n\n                public System.Collections.Generic.Dictionary<(int, int), string> Names { get; private set; } = new();",
            StringComparison.Ordinal));

        var codec = run.GeneratedSource("__RaskCqrsCodecs");

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id is "RASK053" or "RASK347");
        Assert.Contains("value.Window", codec, StringComparison.Ordinal);
        Assert.Contains("value.Names", codec, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }
}
