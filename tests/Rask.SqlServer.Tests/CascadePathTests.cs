using Microsoft.EntityFrameworkCore;

namespace Rask.SqlServer.Tests;

public sealed class CascadeRoot
{
    public Guid Id { get; set; }
}

public sealed class CascadeLeft
{
    public Guid Id { get; set; }

    public Guid RootId { get; set; }
}

public sealed class CascadeRight
{
    public Guid Id { get; set; }

    public Guid RootId { get; set; }
}

public sealed class CascadeLeaf
{
    public Guid Id { get; set; }

    public Guid LeftId { get; set; }

    public Guid? RightId { get; set; }
}

/// <summary>A root whose delete cascades to a leaf through the left table and, setting it null, through the right one too.</summary>
public sealed class DiamondCascadeContext(DbContextOptions<DiamondCascadeContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => CascadeModel.Declare(modelBuilder, DeleteBehavior.SetNull);
}

/// <summary>The same tables, the leaf's reference to the right one acting on nothing: one cascading path to each table.</summary>
public sealed class ChainCascadeContext(DbContextOptions<ChainCascadeContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => CascadeModel.Declare(modelBuilder, DeleteBehavior.NoAction);
}

internal static class CascadeModel
{
    internal static void Declare(ModelBuilder modelBuilder, DeleteBehavior leafToRight)
    {
        modelBuilder.Entity<CascadeLeft>().HasOne<CascadeRoot>().WithMany().HasForeignKey(l => l.RootId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<CascadeRight>().HasOne<CascadeRoot>().WithMany().HasForeignKey(r => r.RootId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<CascadeLeaf>().HasOne<CascadeLeft>().WithMany().HasForeignKey(l => l.LeftId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<CascadeLeaf>().HasOne<CascadeRight>().WithMany().HasForeignKey(l => l.RightId).OnDelete(leafToRight);
    }
}

/// <summary>SQL Server refuses a table reached by two cascading paths (error 1785): Rask refuses the model first, naming both.</summary>
public sealed class CascadePathTests
{
    private const string App = "Server=db;Database=app;User Id=sa;Password=x;TrustServerCertificate=true";

    [Fact]
    public void A_table_reached_by_two_cascading_paths_is_refused_naming_both()
    {
        using var context = new DiamondCascadeContext(Options<DiamondCascadeContext>());

        var refused = Assert.Throws<InvalidOperationException>(() => context.Model);

        Assert.Contains("error 1785", refused.Message, StringComparison.Ordinal);
        Assert.Contains("CascadeLeft → CascadeLeaf", refused.Message, StringComparison.Ordinal);
        Assert.Contains("CascadeRight → CascadeLeaf", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void One_cascading_path_to_each_table_is_a_model_SQL_Server_takes()
    {
        using var context = new ChainCascadeContext(Options<ChainCascadeContext>());

        var model = context.Model;

        Assert.NotNull(model.FindEntityType(typeof(CascadeLeaf)));
    }

    private static DbContextOptions<TContext> Options<TContext>()
        where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>()
            .UseRaskSqlServer(ConfigurationServices.With(new() { ["Rask:ConnectionStrings:App"] = App }))
            .Options;
}
