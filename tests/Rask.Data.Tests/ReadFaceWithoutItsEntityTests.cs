using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Rask.Data.Tests;

/// <summary>
///     The read faces of an assembly are all in the read model, also those whose entity the app's context does not hold: Rask's own
///     tables, in a host that turned their batteries off. Building it warns of none of them.
/// </summary>
public sealed class ReadFaceWithoutItsEntityTests
{
    [Fact]
    public void A_model_whose_context_holds_few_of_the_entities_is_built_with_no_property_mapped_and_then_ignored()
    {
        var said = new List<string>();
        using var write = Db.Use(static () => new SuppliersContext(
            OptionsLayout.LikeAddDbContext<SuppliersContext>().UseSqlite("Data Source=:memory:").Options));
        // Laid out as a host's, so it is no internal service provider more.
        var options = OptionsLayout.LikeAddDbContext<RaskReadDbContext>();
        options.UseSqlite("Data Source=:memory:")
            .LogTo((id, _) => id == CoreEventId.MappedPropertyIgnoredWarning, logged => said.Add(logged.ToString()));
        RaskReadDbContext.Prepare(options);
        using var read = new RaskReadDbContext(options.Options);

        var model = read.Model;

        Assert.NotNull(model.FindEntityType(typeof(SupplierRead))?.FindProperty(nameof(SupplierRead.CreatedAt)));
        Assert.Empty(said);
    }

    private sealed class SuppliersContext(DbContextOptions<SuppliersContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Supplier>();
            modelBuilder.ApplyRaskConventions();
        }
    }
}
