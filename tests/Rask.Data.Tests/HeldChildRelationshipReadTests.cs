using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests.Refunds;

/// <summary>A refund category, holding its countries by a column the table named after an older type.</summary>
public sealed class DiscountCategory : Aggregate<int>
{
    private readonly List<DiscountCategoryCountry> _countries = [];

    public string Name { get; private set; } = "";

    public IReadOnlyList<DiscountCategoryCountry> Countries => _countries;

    public static void Configure(EntityTypeBuilder<DiscountCategory> builder)
    {
        builder.ToTable("DiscountProductCategories");
        builder.HasMany(c => c.Countries).WithOne().HasForeignKey(row => row.DiscountProductCategoryId);
    }
}

/// <summary>A country a category is claimed in, its category's part named after the table's column.</summary>
public sealed partial class DiscountCategoryCountry : Entity<(int DiscountProductCategoryId, Shop.Country)>
{
    private readonly List<DiscountCategoryCountryRate> _rates = [];

    public int DiscountProductCategoryId { get; private set; }

    public IReadOnlyList<DiscountCategoryCountryRate> Rates => _rates;

    public static void Configure(EntityTypeBuilder<DiscountCategoryCountry> builder)
    {
        builder.ToTable("DiscountProductCategoryCountries");
        builder.HasOne<Shop.Country>().WithMany().HasForeignKey(row => row.CountryId);
        builder.HasMany(c => c.Rates).WithOne().HasForeignKey(r => new { r.DiscountProductCategoryId, r.CountryId });
    }
}

/// <summary>A year's rate of a category in a country: a grandchild keyed by its holder's columns and the year.</summary>
public sealed partial class DiscountCategoryCountryRate : Entity<(int DiscountProductCategoryId, int CountryId, int Year)>
{
    public int DiscountProductCategoryId { get; private set; }

    public int CountryId { get; private set; }

    public int Year { get; private set; }

    public decimal Percent { get; private set; }

    public static void Configure(EntityTypeBuilder<DiscountCategoryCountryRate> builder) =>
        builder.ToTable("DiscountProductCategoryCountryRates");
}

/// <summary>A rebate category, its countries keyed by the category itself.</summary>
public sealed class RebateCategory : Aggregate<int>
{
    private readonly List<RebateCategoryCountry> _countries = [];

    public IReadOnlyList<RebateCategoryCountry> Countries => _countries;

    public static void Configure(EntityTypeBuilder<RebateCategory> builder)
    {
        builder.ToTable("RebateCategories");
        builder.HasMany(c => c.Countries).WithOne().HasForeignKey(row => row.RebateCategoryId);
    }
}

/// <summary>A country a rebate category is claimed in, keyed by the pair of aggregates.</summary>
public sealed partial class RebateCategoryCountry : Entity<(RebateCategory, Shop.Country)>
{
    public static void Configure(EntityTypeBuilder<RebateCategoryCountry> builder) =>
        builder.ToTable("RebateCategoryCountries");
}

/// <summary>The context the refund tests open.</summary>
public sealed class RefundContext(DbContextOptions<RefundContext> options) : RaskDbContext(options);

/// <summary>
/// A child a root holds by a relationship its <c>Configure</c> declares reads back to the root over that one column —
/// a key part named after the table's column, the aggregate spelled as a part, or a grandchild's columns — with no
/// shadow column the table has not got.
/// </summary>
public sealed class HeldChildRelationshipReadTests : IAsyncLifetime
{
    private readonly InMemorySqlite _sqlite = new();
    private ServiceProvider _app;

    // The model surface pointed at this class's app for the test's flow alone (Db.Use): a constructor runs in the flow
    // its test does, which InitializeAsync, being async, does not hand on.
    private readonly IDisposable _db;

    public HeldChildRelationshipReadTests()
    {
        var connection = _sqlite.ConnectionString;
        var services = new ServiceCollection();
        services.AddRaskEvents();
        services.AddRaskData<RefundContext>();
        services.AddDbContextFactory<RefundContext>((sp, o) => o
            .UseSqlite(connection)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
        // No ConfigureWarnings(Throw ShadowForeignKeyPropertyCreated) here: each test asserts the face has no shadow
        // property, and a warning configuration is one more EF Core service provider (ServiceProviderBudget).
        services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(connection));

        _app = services.BuildServiceProvider(validateScopes: true);
        _db = Db.Use(_app);
    }

    public async ValueTask InitializeAsync()
    {
        await using var context = await _app.GetRequiredService<IDbContextFactory<RefundContext>>()
            .CreateDbContextAsync(TestContext.Current.CancellationToken);
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE "Countries" ("id" INTEGER NOT NULL PRIMARY KEY);
            CREATE TABLE "DiscountProductCategories" ("id" INTEGER NOT NULL PRIMARY KEY, "name" TEXT NOT NULL);
            CREATE TABLE "DiscountProductCategoryCountries" (
                "discount_product_category_id" INTEGER NOT NULL, "country_id" INTEGER NOT NULL,
                PRIMARY KEY ("discount_product_category_id", "country_id"));
            CREATE TABLE "DiscountProductCategoryCountryRates" (
                "discount_product_category_id" INTEGER NOT NULL, "country_id" INTEGER NOT NULL, "year" INTEGER NOT NULL,
                "percent" TEXT NOT NULL, PRIMARY KEY ("discount_product_category_id", "country_id", "year"));
            CREATE TABLE "RebateCategories" ("id" INTEGER NOT NULL PRIMARY KEY);
            CREATE TABLE "RebateCategoryCountries" (
                "rebate_category_id" INTEGER NOT NULL, "country_id" INTEGER NOT NULL,
                PRIMARY KEY ("rebate_category_id", "country_id"));
            INSERT INTO "Countries" VALUES (19), (23);
            INSERT INTO "DiscountProductCategories" VALUES (1, 'Box'), (2, 'Tube');
            INSERT INTO "DiscountProductCategoryCountries" VALUES (1, 19), (1, 23), (2, 23);
            INSERT INTO "DiscountProductCategoryCountryRates" VALUES (1, 23, 2026, '21.5');
            INSERT INTO "RebateCategories" VALUES (5), (6);
            INSERT INTO "RebateCategoryCountries" VALUES (5, 19), (6, 19), (6, 23);
            """,
            TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _db.Dispose();
        await _app.DisposeAsync();
        _sqlite.Dispose();
    }

    [Fact]
    public async Task A_named_key_part_the_root_holds_its_children_by_is_the_foreign_key_back_to_the_root()
    {
        await using var read = await OpenReadAsync();

        var face = read.Model.FindEntityType(typeof(DiscountCategoryCountryRead))!;
        var toRoot = Assert.Single(face.GetForeignKeys(), static k => k.PrincipalEntityType.ClrType == typeof(DiscountCategoryRead));

        Assert.DoesNotContain(face.GetProperties(), static p => p.IsShadowProperty());
        Assert.Equal(["DiscountProductCategoryId"], toRoot.Properties.Select(static p => p.Name));
    }

    [Fact]
    public async Task A_country_reads_its_category_through_the_named_key_part()
    {
        var names = await DiscountCategoryCountry.Where(c => c.CountryId == 23).OrderBy(c => c.DiscountProductCategoryId)
            .Select(c => c.DiscountCategory.Name);

        Assert.Equal(["Box", "Tube"], names);
    }

    [Fact]
    public async Task A_category_reads_its_countries_through_the_named_key_part()
    {
        var counts = await DiscountCategory.OrderBy(c => c.Id).Select(c => c.Countries.Count);

        Assert.Equal([2, 1], counts);
    }

    [Fact]
    public async Task A_root_part_spelled_as_the_aggregate_is_the_foreign_key_back_to_the_root()
    {
        await using var read = await OpenReadAsync();

        var face = read.Model.FindEntityType(typeof(RebateCategoryCountryRead))!;
        var toRoot = Assert.Single(face.GetForeignKeys(), static k => k.PrincipalEntityType.ClrType == typeof(RebateCategoryRead));
        var counts = await RebateCategory.OrderBy(c => c.Id).Select(c => c.Countries.Count);

        Assert.DoesNotContain(face.GetProperties(), static p => p.IsShadowProperty());
        Assert.Equal(["RebateCategoryId"], toRoot.Properties.Select(static p => p.Name));
        Assert.Equal([1, 2], counts);
    }

    [Fact]
    public async Task A_grandchild_reads_back_to_the_child_holding_it_over_the_childs_columns()
    {
        await using var read = await OpenReadAsync();

        var face = read.Model.FindEntityType(typeof(DiscountCategoryCountryRateRead))!;
        var toChild = Assert.Single(face.GetForeignKeys(), static k => k.PrincipalEntityType.ClrType == typeof(DiscountCategoryCountryRead));
        var names = await DiscountCategoryCountryRate.Select(r => r.DiscountCategoryCountry.DiscountCategory.Name);

        Assert.DoesNotContain(face.GetProperties(), static p => p.IsShadowProperty());
        Assert.Equal(["DiscountProductCategoryId", "CountryId"], toChild.Properties.Select(static p => p.Name));
        Assert.Equal(["Box"], names);
    }

    private ValueTask<RaskReadDbContext> OpenReadAsync() =>
        new(_app.GetRequiredService<IDbContextFactory<RaskReadDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken));
}
