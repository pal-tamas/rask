using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// Drives <see cref="ModelInputGenerator"/> over hand-written entities.
/// </summary>
/// <remarks>
/// Every case compiles the emitted source back into the compilation: an <c>[UnsafeAccessor]</c> whose
/// signature is wrong still compiles, but an extension block that names a type
/// wrongly does not — and that is the failure a green generator build would otherwise hide. Whether an
/// accessor finds its member at RUNTIME is Rask.Data.Tests' question.
/// </remarks>
public class ModelInputGeneratorTests
{
    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source, new ModelInputGenerator(), "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void The_writes_doc_comment_names_no_form_model_and_resolves_in_a_documented_build()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Chip : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Chip() { }
                public string Name { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """);

        var source = run.GeneratedSource("Shop.ChipModel");
        var documented = CSharpSyntaxTree.ParseText(
            source,
            new CSharpParseOptions(LanguageVersion.Latest, DocumentationMode.Diagnose),
            path: "ChipModel.g.cs",
            cancellationToken: TestContext.Current.CancellationToken);
        var unresolved = run.Compilation.AddSyntaxTrees(documented).GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(d => d.Id == "CS1574" && d.Location.SourceTree == documented);

        Assert.Contains("public static partial class ChipModelExtensions", source, StringComparison.Ordinal);
        Assert.DoesNotContain("<see cref=\"global::Shop.ChipModel\" />", source, StringComparison.Ordinal);
        Assert.Empty(unresolved);
    }

    [Fact]
    public void Every_aggregate_is_versioned_so_a_delete_takes_an_optional_version()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Tag : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                public string Label { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "Delete(global::System.Guid id, global::Rask.Values.RowVersion? version = null, global::Microsoft.EntityFrameworkCore.DbContext? db = null, ",
            run.GeneratedSource("Shop.TagModel"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void An_internal_entity_gets_internal_members_and_a_global_one_compiles()
    {
        var run = Run("""
            using Rask.Data;
            internal sealed class Note : Aggregate<int>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Note() { }
                public string Text { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());

        var source = run.GeneratedSource("NoteModel");
        Assert.DoesNotContain("class NoteModel\n", source, StringComparison.Ordinal);
        Assert.Contains("internal static partial class NoteModelExtensions", source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Product.Update(id, p => { })", false)]
    [InlineData("Product.Delete(id)", false)]
    [InlineData("Product.Find(id)", false)]
    [InlineData("Product.UpdateAsync(id, p => { })", true)]
    [InlineData("Product.DeleteAsync(id)", true)]
    [InlineData("Product.FindAsync(id)", true)]
    public void An_aggregates_verbs_carry_no_Async_suffix(string call, bool refused)
    {
        var run = Run($$"""
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Shop;
            public sealed class Product : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                public string Name { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            public static class Caller
            {
                public static Task Go(Guid id) => {{call}};
            }
            """);

        var errors = CallSiteErrors(run);

        if (refused)
        {
            Assert.Contains("CS0117", errors);
        }
        else
        {
            Assert.Empty(errors);
        }
    }

    private static List<string> CallSiteErrors(GeneratorRun run)
    {
        var generated = run.RunResult.Results
            .SelectMany(r => r.GeneratedSources)
            .Select(s => CSharpSyntaxTree.ParseText(
                s.SourceText, new CSharpParseOptions(LanguageVersion.Latest), path: s.HintName))
            .ToArray();

        return run.Compilation.AddSyntaxTrees(generated)
            .GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.Id)
            .ToList();
    }

    // ---- RaskReadFacesOnly: a package that maps its own tables ---------------------------------------

    private static GeneratorRun RunAll(string source, IReadOnlyDictionary<string, string>? options) =>
        GeneratorHarness.Run(
            source,
            [new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            options,
            "Rask.Data",
            "Rask.Core",
            "Microsoft.EntityFrameworkCore");

    [Fact]
    public void RaskReadFacesOnly_emits_the_read_face_and_nothing_else()
    {
        var run = RunAll(
            """
            using System;
            using Rask.Data;
            namespace Rask.Auth;
            public sealed class Session : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                public Guid UserId { get; private set; }

                public new void Delete() => base.Delete();
            }
            """,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["build_property.RaskReadFacesOnly"] = "true",
            });

        // What a package querying somebody else's table needs.
        Assert.True(run.HasGeneratedSource("SessionRead"));
        Assert.True(run.HasGeneratedSource("__RaskReadModelRegistry"));

        // NOT the registry: it is applied from a [ModuleInitializer], so a contribution here would map this
        // table into every app that references the package — auth switched off included — and a second time
        // for one that maps it by hand.
        Assert.False(run.HasGeneratedSource("__RaskModelRegistry"));
        Assert.False(run.HasGeneratedSource("__RaskDbSets"));

        // And not the writes: nothing should save one of these but the package's own code — and the assembly says so,
        // for Rask.Data's generic x.Save() to refuse its rows.
        Assert.False(run.HasGeneratedSource("SessionModel"));
        Assert.Contains("[assembly: global::Rask.Data.ReadFacesOnlyAttribute]", run.GeneratedSource("__RaskReadFacesOnly"), StringComparison.Ordinal);

        // Nor a picker's members: they name Rask.Core's IChoiceSource, and Rask.Storage references no Rask.Core.
        Assert.DoesNotContain("IChoiceSource", run.GeneratedSource("SessionRead"), StringComparison.Ordinal);

        // The statement over many is there, as RASK187 tells to write it.
        Assert.Contains("Task<int> ExecuteUpdate(", run.GeneratedSource("SessionRead"), StringComparison.Ordinal);
        Assert.Contains("Task<int> ExecuteDelete(", run.GeneratedSource("SessionRead"), StringComparison.Ordinal);
        Assert.DoesNotContain("GetAsyncEnumerator", run.GeneratedSource("SessionRead"), StringComparison.Ordinal);
    }

    [Fact]
    public void Without_the_property_everything_is_generated_as_before()
    {
        var run = RunAll(
            """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                public string Reference { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """,
            options: null);

        Assert.True(run.HasGeneratedSource("OrderRead"));
        Assert.True(run.HasGeneratedSource("__RaskModelRegistry"));
        Assert.True(run.HasGeneratedSource("__RaskDbSets"));
        Assert.True(run.HasGeneratedSource("OrderModel"));
        Assert.Contains("global::Rask.IChoiceSource<global::System.Guid> Choices(", run.GeneratedSource("OrderRead"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_child_entity_gets_a_pickers_members_like_its_aggregate()
    {
        var run = RunAll(
            """
            using System;
            using System.Collections.Generic;
            using Rask.Data;
            namespace Club;
            public sealed class Shooter : Aggregate<int>, IBelongsTo<IntTenant>
            {
                private readonly List<Shelf> _shelves = [];
                public IReadOnlyList<Shelf> Shelves => _shelves;
            }
            public sealed class Shelf : Entity<int>
            {
                public string Serial { get; private set; } = "";
            }
            public sealed class IntTenant : Rask.Data.Aggregate<int> { }
            """,
            options: null);

        var shelf = run.GeneratedSource("ShelfRead");

        Assert.Contains("global::Rask.IChoiceSource<int> Choices(", shelf, StringComparison.Ordinal);
        Assert.Contains("Choice(int? id,", shelf, StringComparison.Ordinal);
        Assert.Contains("ChoicePage(", shelf, StringComparison.Ordinal);
    }

    [Fact]
    public void The_generators_copy_of_the_trait_bits_still_matches_TraitSet()
    {
        // The generator targets netstandard2.0 and never loads Rask.Data, so it restates these values. A
        // member renumbered on the enum would otherwise register the wrong convention.
        Assert.Equal((int)global::Rask.Data.TraitSet.Created, global::Rask.Generators.Shared.AggregateShape.Created);
        Assert.Equal((int)global::Rask.Data.TraitSet.Updated, global::Rask.Generators.Shared.AggregateShape.Updated);
        Assert.Equal((int)global::Rask.Data.TraitSet.Versioned, global::Rask.Generators.Shared.AggregateShape.Versioned);
        Assert.Equal((int)global::Rask.Data.TraitSet.Deletable, global::Rask.Generators.Shared.AggregateShape.Deletable);
        Assert.Equal((int)global::Rask.Data.TraitSet.PerTenant, global::Rask.Generators.Shared.AggregateShape.PerTenant);
    }

    [Fact]
    public void The_generators_archive_bit_matches_the_registrys_and_is_no_TraitSet_member()
    {
        var registry = typeof(global::Rask.Data.ConventionRegistry)
            .GetField("Archivable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

        var bit = (int)(global::Rask.Data.TraitSet)registry.GetValue(null)!;

        Assert.Equal(global::Rask.Generators.Shared.AggregateShape.Archivable, bit);
        Assert.False(System.Enum.IsDefined(typeof(global::Rask.Data.TraitSet), bit));
        Assert.All(System.Enum.GetValues<global::Rask.Data.TraitSet>(), t => Assert.Equal(0, (int)t & bit));
    }

    [Fact]
    public void An_aggregate_gets_no_form_model_and_keeps_its_update_and_delete()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Passkey : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                public string Name { get; private set; } = "";
                public void Rename(string name) => Name = name;

                public new void Delete() => base.Delete();
            }
            """);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());

        var source = run.GeneratedSource("Shop.PasskeyModel");

        // No model type, and nothing that takes one.
        Assert.DoesNotContain("partial class PasskeyModel\n", source.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain(" Model(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ToModel()", source, StringComparison.Ordinal);
        Assert.DoesNotContain("__Apply", source, StringComparison.Ordinal);
        Assert.DoesNotContain("__Fill", source, StringComparison.Ordinal);

        // The BEHAVIOUR writes are untouched — none of them ever took a model.
        Assert.DoesNotContain("Create(global::System.Action<global::Shop.Passkey> apply", source, StringComparison.Ordinal);
        Assert.Contains("Update(global::System.Guid id, global::System.Action<global::Shop.Passkey> apply", source, StringComparison.Ordinal);
        Assert.Contains("Delete(global::System.Guid id", source, StringComparison.Ordinal);
    }

    // ---- A public Delete(): whether Delete is generated ----------------------------------------------

    [Fact]
    public void A_deletable_aggregate_calls_its_own_Delete_and_Rask_Datas_one_Save_and_none_is_generated_for_it()
    {
        var run = Run($$"""
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Shop;
            public sealed class QueuedFile : Aggregate<Guid>
            {
                public bool Expired { get; private set; }
                public new void Delete() => base.Delete();
            }
            public static class Sweeper
            {
                public static Task Drop(QueuedFile file)
                {
                    file.Delete();
                    return file.Save();
                }
            }
            """);

        var source = run.GeneratedSource("Shop.QueuedFileModel");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(" Save(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("MarkDeleted", source, StringComparison.Ordinal);
        Assert.False(run.HasGeneratedSource("__RaskReadFacesOnly"));
    }

    [Fact]
    public void An_aggregate_without_a_public_Delete_has_no_Delete_to_mark_it_with_its_base_one_is_protected()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Ledger : Aggregate<Guid>
            {
                public decimal Total { get; private set; }
            }
            public static class Sweeper
            {
                public static void Drop(Ledger ledger) => ledger.Delete();
            }
            """);

        var errors = run.GeneratedCompileErrors();

        Assert.Contains(errors, static e => e.Id == "CS0122" && e.GetMessage(CultureInfo.InvariantCulture).Contains("Delete", StringComparison.Ordinal));
    }

    [Fact]
    public void An_aggregate_without_a_public_Delete_gets_no_Delete_and_keeps_every_other_write()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Invoice : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                public string Status { get; private set; } = "Open";
                public void Cancel() => Status = "Cancelled";
            }
            """);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());

        var source = run.GeneratedSource("Shop.InvoiceModel");
        Assert.DoesNotContain("Delete(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Create(global::System.Action<global::Shop.Invoice> apply", source, StringComparison.Ordinal);
        Assert.Contains("Update(global::System.Guid id, global::System.Action<global::Shop.Invoice> apply", source, StringComparison.Ordinal);
        Assert.DoesNotContain("InvoiceModel model", source, StringComparison.Ordinal);
    }

    [Fact]
    public void A_class_that_declares_a_public_Delete_gets_a_generated_Delete_that_calls_it_first()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Invoice : Aggregate<Guid>
            {
                public string Status { get; private set; } = "Open";
                public new void Delete() => base.Delete();
            }
            """);

        var source = run.GeneratedSource("Shop.InvoiceModel");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Delete(global::System.Guid id", source, StringComparison.Ordinal);
        Assert.Contains(".Delete<global::Shop.Invoice>(id!, version, static __x => __x.Delete(), db, cancellationToken);", source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Aggregate<Guid>", true)]
    [InlineData("Aggregate<Guid>", false, "public new void Delete() => base.Delete();")]   // the control: the call DOES bind when Delete exists
    public void Calling_Delete_on_an_aggregate_that_is_not_deletable_does_not_compile(string @base, bool refused, string member = "")
    {
        // The mistake is a build error at the call site, not a runtime surprise.
        var run = Run($$"""
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Shop;
            public sealed class Invoice : {{@base}}
            {
                public string Status { get; private set; } = "Open";
                {{member}}
            }
            public static class Caller
            {
                public static Task Go(Guid id) => Invoice.Delete(id, new Rask.Values.RowVersion(1));
            }
            """);

        var errors = CallSiteErrors(run);

        // CS1501 or CS0122, not CS0117 alone: lookup meets the instance Delete() — the aggregate's own public one, or the
        // protected base — and refuses the call that way.
        if (refused)
        {
            Assert.Contains(errors, static e => e is "CS0117" or "CS1501" or "CS0122");
        }
        else
        {
            Assert.Empty(errors);
        }
    }

    [Fact]
    public void An_aggregate_keeps_its_read_face()
    {
        // The read face is not negotiable: querying works through read models, so an aggregate able to switch
        // its own off would be one that nothing can read.
        var run = GeneratorHarness.Run(
            """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Passkey : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                public string Name { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """,
            new ReadModelGenerator(),
            "Rask.Data",
            "Rask.Core",
            "Microsoft.EntityFrameworkCore");

        Assert.Contains("class PasskeyRead", run.GeneratedSource("Shop_PasskeyRead"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_child_gets_no_writes_of_its_own()
    {
        var run = Run("""
            using System;
            using System.Collections.Generic;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private readonly List<OrderLine> _lines = [];
                public IReadOnlyCollection<OrderLine> Lines => _lines;

                public new void Delete() => base.Delete();
            }
            public sealed class OrderLine : Entity<Guid>
            {
                public int Quantity { get; private set; }
            }
            """);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());

        // A child is created, changed and removed as part of the aggregate that holds it, never off its own type.
        Assert.Contains("Find(global::System.Guid id", run.GeneratedSource("Shop.OrderModel"), StringComparison.Ordinal);
        Assert.False(run.HasGeneratedSource("Shop.OrderLineModel"));
    }

    [Fact]
    public void A_collection_of_aggregates_is_RASK087_and_is_not_a_child()
    {
        var run = Run("""
            using System;
            using System.Collections.Generic;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private readonly List<Shipment> _shipments = [];
                private Order() { }
                public IReadOnlyCollection<Shipment> Shipments => _shipments;

                public new void Delete() => base.Delete();
            }
            public sealed class Shipment : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Shipment() { }
                public string Carrier { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """);

        var diagnostic = Assert.Single(run.Diagnostics);
        Assert.Equal("RASK087", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.EndsWith("/docs/guides/diagnostics/#rask087", diagnostic.Descriptor.HelpLinkUri, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());

        // A collection is fixed on the OTHER side — the shipment holds the order's id, not the reverse.
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        Assert.Contains("let each 'Shipment' hold Order's id", message, StringComparison.Ordinal);
        Assert.Contains("Shipment.Where(…)", message, StringComparison.Ordinal);

        // Another aggregate is somebody else's data: nothing about it reaches this one's writes.
        var order = run.GeneratedSource("Shop.OrderModel");
        Assert.DoesNotContain("Shipments", order, StringComparison.Ordinal);

        // And the shipment keeps its own writes, because it is a root.
        Assert.Contains("Find(global::System.Guid id", run.GeneratedSource("Shop.ShipmentModel"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_reference_to_one_aggregate_is_RASK087_and_names_the_BelongsTo_that_replaces_it()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Order() { }
                public Customer Customer { get; private set; } = null!;

                public new void Delete() => base.Delete();
            }
            public sealed class Customer : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Customer() { }
                public string Name { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """);

        var diagnostic = Assert.Single(run.Diagnostics);
        Assert.Equal("RASK087", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);

        // The fix is a reference on THIS side, holding the target's own key type, and the reader is told
        // where the join went rather than being left to wonder.
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        Assert.Contains("'BelongsTo<Customer> Customer'", message, StringComparison.Ordinal);
        Assert.Contains("stores only its Guid id", message, StringComparison.Ordinal);
        Assert.Contains("Order.Where(…)", message, StringComparison.Ordinal);
        Assert.Contains("included back as 'Customer'", message, StringComparison.Ordinal);

        // Nothing about the customer reaches the order's writes.
        Assert.DoesNotContain("Customer", run.GeneratedSource("Shop.OrderModel"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_reference_to_a_CHILD_entity_is_not_RASK087()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Order() { }
                public OrderNote Note { get; private set; } = null!;

                public new void Delete() => base.Delete();
            }
            public sealed class OrderNote : Entity<Guid>
            {
                private OrderNote() { }
                public string Text { get; private set; } = "";
            }
            """);

        // The border is between AGGREGATES. A part of this one is a part, and holding it is the point.
        Assert.DoesNotContain(run.Diagnostics, d => d.Id == "RASK087");
    }

    [Fact]
    public void An_aggregate_that_says_nothing_of_a_version_gets_an_update_that_compares_the_one_it_is_given()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Depot : Aggregate<int>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Depot() { }
                public string Name { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """);

        var source = run.GeneratedSource("Shop.DepotModel");

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Rask.Values.RowVersion? version = null, ", source, StringComparison.Ordinal);
        Assert.Contains(".Update<global::Shop.Depot>(id!, version, apply, db, cancellationToken);", source, StringComparison.Ordinal);
    }
}
