using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>public BelongsToTenant&lt;ProductCategory&gt;? Category { get; private set; }</c> on a shared aggregate: its
///     registration, the typed id's conversion, the read face's tenant value and navigation, the roles a tenant-only save
///     asks, and the declarations that cannot be mapped (RASK224).
/// </summary>
public class BelongsToTenantGeneratorTests
{
    private const string Catalog = """
        using System;
        using Rask.Data;
        namespace Catalog;

        public sealed class Tenant : Aggregate<Guid>, ITenant
        {
            public string Name { get; private set; } = "";
        }

        public readonly partial record struct ProductCategoryId(Guid Value);

        public sealed class ProductCategory : Aggregate<ProductCategoryId>, IBelongsTo<Tenant>
        {
            public Guid? TenantId { get; private set; }
            public string Name { get; private set; } = "";
        }
        """;

    private const string Product = Catalog + """
        public sealed class Product : Aggregate<Guid>, ISharedBy<Tenant>
        {
            public string Name { get; private set; } = "";

            public BelongsToTenant<ProductCategory>? Category { get; private set; }

            public void Classify(ProductCategoryId category) => Category = category;

            public void Unclassify() => Category = null;

            public bool Is(ProductCategoryId category) => Category == category && Category?.Id == category && Category != null;
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new BelongsToGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data",
            "Rask.Cqrs",
            "Microsoft.EntityFrameworkCore");

    private static IEnumerable<string> Rask224(GeneratorRun run) =>
        run.Diagnostics.Where(static d => d.Id == "RASK224").Select(static d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void A_tenant_reference_is_set_from_its_typed_id_or_null_and_registered_with_its_nullable_column()
    {
        var run = Run(Product);

        var registration = run.GeneratedSource("Catalog.Product.BelongsTo");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(Rask224(run));
        Assert.Contains(
            "DeclareBelongsToTenant<global::Catalog.Product, global::Catalog.ProductCategory, global::Catalog.ProductCategoryId?>(",
            registration,
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_aggregate_referred_to_gets_its_typed_Id_and_its_id_the_conversion_to_a_tenant_reference()
    {
        var generated = Run(Product).GeneratedSource("Catalog.ProductCategory.References");

        Assert.Contains("extension(global::Rask.Data.BelongsToTenant<global::Catalog.ProductCategory>? reference)", generated, StringComparison.Ordinal);
        Assert.Contains("implicit operator global::Rask.Data.BelongsToTenant<global::Catalog.ProductCategory>(ProductCategoryId id)", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("global::Rask.Data.BelongsTo<", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_read_face_shows_the_tenants_id_and_navigation_read_off_its_sharing_row()
    {
        var run = Run(Product);

        var face = run.GeneratedSource("Catalog_ProductRead");
        var registry = run.GeneratedSource("__RaskReadModelRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public global::Catalog.ProductCategoryId? CategoryId => __TenantValues.Count > 0 ? __TenantValues[0].CategoryId : null;", face, StringComparison.Ordinal);
        Assert.Contains("public global::Catalog.ProductCategoryRead? Category => __TenantValues.Count > 0 ? __TenantValues[0].Category : null;", face, StringComparison.Ordinal);
        Assert.Contains("public sealed class ProductReadTenantValues", face, StringComparison.Ordinal);
        Assert.Contains("TenantValues = new global::Rask.Data.ReadTenantValuesMapping(typeof(global::Catalog.ProductReadTenantValues)", registry, StringComparison.Ordinal);
        Assert.DoesNotContain("BelongsToTenant", face, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public sealed class Product : Aggregate<Guid>", "BelongsToTenant<ProductCategory>?", "'Product' is not shared by the tenants")]
    [InlineData("public sealed class Product : Aggregate<Guid>, ISharedBy<Tenant>", "BelongsToTenant<ProductCategory>", "it is not nullable")]
    [InlineData("public sealed class Product : Aggregate<Guid>, ISharedBy<Tenant>", "BelongsToTenant<Tenant>?", "'Tenant' is the tenant")]
    [InlineData("public sealed class Product : Entity<Guid>", "BelongsToTenant<ProductCategory>?", "'Product' is no aggregate")]
    public void A_tenant_reference_Rask_cannot_keep_is_RASK224(string declaration, string type, string reason)
    {
        var run = Run(Catalog + $$"""
            {{declaration}}
            {
                public {{type}} Category { get; private set; }
            }
            """);

        var messages = Rask224(run).ToList();

        Assert.Contains(messages, message => message.Contains(reason, StringComparison.Ordinal));
        Assert.All(messages, static m => Assert.StartsWith("'Product.Category' cannot be a BelongsToTenant: ", m, StringComparison.Ordinal));
        Assert.False(run.HasGeneratedSource("Catalog.Product.BelongsTo"));
    }

    [Fact]
    public void A_form_over_a_step_taking_the_id_is_filled_from_the_tenants_value_and_compiles()
    {
        var run = GeneratorHarness.Run(
            Catalog + """
                public sealed partial class Product : Aggregate<Guid>, ISharedBy<Tenant>
                {
                    private Product() { }
                    public string Name { get; private set; } = "";
                    public BelongsToTenant<ProductCategory>? Category { get; private set; }
                    public void Classify(ProductCategoryId category) => Category = category;
                    public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Product> b) =>
                        b.Operation(p => p.Classify, roles: "clerk");
                }
                """,
            [new OperationGenerator(), new BelongsToGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

        var forms = run.GeneratedSource("Catalog.Product.OperationForms");
        var operations = run.GeneratedSource("Catalog.Product.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Category = (global::Catalog.ProductCategoryId?)aggregate.Category?.Key", forms, StringComparison.Ordinal);
        Assert.Contains("GeneratedOperations.OwnRoles<global::Catalog.Product>(\"Classify\", \"clerk\");", operations, StringComparison.Ordinal);
    }

    [Fact]
    public void The_RASK224_descriptor_is_an_error_with_its_help_link()
    {
        var descriptor = BelongsToGenerator.Rask224;

        Assert.Equal(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
        Assert.EndsWith("#rask224", descriptor.HelpLinkUri, StringComparison.Ordinal);
    }
}
