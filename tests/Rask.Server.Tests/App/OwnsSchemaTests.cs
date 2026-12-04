using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Hosting;

namespace Rask.Server.Tests.App;

/// <summary>
///     <c>AddRaskData&lt;TContext&gt;(…).OwnsSchema()</c>: a hand-wired host checks its database against its migrations as
///     it starts — and applies them there only in Development, or where <c>Rask:Database:MigrateOnStart</c> says so.
///     Everywhere else <c>rask db migrate</c> applies them, as <c>rask deploy</c>'s own step.
/// </summary>
/// <remarks>
///     Against a real SQLite database and two hand-written migrations, <see cref="LedgerBaseline"/> and
///     <see cref="LedgerMemo"/>; the host is started and stopped as a deploy starts it.
/// </remarks>
public sealed class OwnsSchemaTests : IDisposable
{
    private readonly LedgerDatabase _db = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_host_with_a_pending_migration_refuses_to_start_in_Production_and_names_it()
    {
        using var host = Host(Environments.Production);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(Token));

        Assert.Contains($"{LedgerBaseline.Id}, {LedgerMemo.Id} are not applied", refused.Message, StringComparison.Ordinal);
        Assert.Contains("rask db migrate", refused.Message, StringComparison.Ordinal);
        Assert.True(await _db.IsEmpty(), "a start that only checks writes nothing");
    }

    [Fact]
    public async Task A_host_whose_database_rask_db_migrate_brought_up_starts_in_Production()
    {
        using (var step = Host(Environments.Production))
        {
            Assert.Equal(0, await AppCommand.RunAsync(step.Services, ["rask", "db", "migrate"], TextWriter.Null, TextWriter.Null, Token));
        }

        using var host = Host(Environments.Production);
        await host.StartAsync(Token);
        await host.StopAsync(Token);

        Assert.Equal([LedgerBaseline.Id, LedgerMemo.Id], await _db.History());
    }

    [Fact]
    public async Task In_Development_the_host_applies_its_migrations_as_it_starts()
    {
        using var host = Host(Environments.Development);

        await host.StartAsync(Token);
        await host.StopAsync(Token);

        Assert.Equal([LedgerBaseline.Id, LedgerMemo.Id], await _db.History());
    }

    [Fact]
    public async Task The_setting_lets_a_Production_host_migrate_as_it_starts()
    {
        using var host = Host(Environments.Production, setting: "true");

        await host.StartAsync(Token);
        await host.StopAsync(Token);

        Assert.Equal([LedgerBaseline.Id, LedgerMemo.Id], await _db.History());
    }

    [Fact]
    public async Task The_setting_turned_off_makes_a_Development_host_only_check()
    {
        using var host = Host(Environments.Development, setting: "false");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(Token));

        Assert.Contains("The database is behind LedgerContext", refused.Message, StringComparison.Ordinal);
        Assert.Empty(await _db.History());
    }

    [Fact]
    public async Task Two_hosts_migrating_together_apply_each_migration_once()
    {
        using var blue = Host(Environments.Development);
        using var green = Host(Environments.Development);

        await Task.WhenAll(blue.StartAsync(Token), green.StartAsync(Token));
        await Task.WhenAll(blue.StopAsync(Token), green.StopAsync(Token));

        Assert.Equal([LedgerBaseline.Id, LedgerMemo.Id], await _db.History());
    }

    [Fact]
    public async Task Rask_db_migrate_runs_each_migration_command_without_a_timeout_of_its_own()
    {
        var witness = new MemoTimeoutWitness();
        using var host = Host(Environments.Production, witness: witness);

        var exit = await AppCommand.RunAsync(host.Services, ["rask", "db", "migrate"], TextWriter.Null, TextWriter.Null, Token);

        Assert.Equal(0, exit);
        Assert.Equal(0, witness.AddingTheMemo);
    }

    [Fact]
    public async Task Without_OwnsSchema_a_hand_wired_host_leaves_the_database_alone()
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(
            new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });
        builder.Services.AddRaskData<LedgerContext>(o => o.UseSqlite(_db.Connection));
        using var host = builder.Build();

        await host.StartAsync(Token);
        await host.StopAsync(Token);

        Assert.True(await _db.IsEmpty(), "nothing should have created a table in the database");
    }

    public void Dispose() => _db.Dispose();

    private IHost Host(string environment, string? setting = null, MemoTimeoutWitness? witness = null)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(
            new HostApplicationBuilderSettings { EnvironmentName = environment });
        if (setting is not null)
        {
            builder.Configuration["Rask:Database:MigrateOnStart"] = setting;
        }

        builder.Services
            .AddRaskData<LedgerContext>(o =>
            {
                o.UseSqlite(_db.Connection);
                if (witness is not null)
                {
                    o.AddInterceptors(witness);
                }
            })
            .OwnsSchema();
        return builder.Build();
    }
}

/// <summary>A row of the table the migrations below make.</summary>
public sealed class Shelf
{
    public int Id { get; set; }

    public string Title { get; set; } = "";

    public string? Memo { get; set; }
}

/// <summary>A hand-wired host's context with two migrations: the table, then a column added to it.</summary>
public sealed class LedgerContext(DbContextOptions<LedgerContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.AddRaskBatteriesOutsideMigrations().Entity<Shelf>().ToTable("Ledgers");
}

[DbContext(typeof(LedgerContext))]
[Migration(Id)]
public sealed class LedgerBaseline : Migration
{
    public const string Id = "20261101000000_Baseline";

    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.CreateTable(
            name: "Ledgers",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
                Title = table.Column<string>(type: "TEXT", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_Ledgers", x => x.Id));
}

[DbContext(typeof(LedgerContext))]
[Migration(Id)]
public sealed class LedgerMemo : Migration
{
    public const string Id = "20261102000000_Memo";

    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name: "Memo", table: "Ledgers", type: "TEXT", nullable: true);
}

[DbContext(typeof(LedgerContext))]
public sealed class LedgerContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "10.0.13");
        modelBuilder.Entity("Rask.Server.Tests.App.Shelf", b =>
        {
            b.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("INTEGER");
            b.Property<string>("Memo").HasColumnType("TEXT");
            b.Property<string>("Title").IsRequired().HasColumnType("TEXT");
            b.HasKey("Id");
            b.ToTable("Ledgers");
        });
    }
}
