using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests;

/// <summary>
///     Several apps in one process, each pointed at its own database: outside any work a flow opens its own app's, never
///     another's and never a disposed one's.
/// </summary>
public sealed class ConfiguredDatabasesTests
{
    private static readonly Func<DbContext> First = static () => throw new NotSupportedException("first");
    private static readonly Func<DbContext> Second = static () => throw new NotSupportedException("second");
    private static readonly Func<DbContext> Third = static () => throw new NotSupportedException("third");

    private readonly ConfiguredDatabases _databases = new();

    [Fact]
    public async Task A_flow_goes_on_with_the_app_configured_in_it_whichever_came_later_elsewhere()
    {
        _databases.Use(new DatabaseRoot(), First);
        await ElsewhereAsync(new DatabaseRoot(), Second);

        Assert.Same(First, _databases.Current);
    }

    [Fact]
    public async Task An_app_disposed_in_the_middle_takes_nothing_from_the_others()
    {
        using var second = new DatabaseRoot();
        _databases.Use(new DatabaseRoot(), First);
        await ElsewhereAsync(second, Second);
        await ElsewhereAsync(new DatabaseRoot(), Third);

        second.Dispose();

        Assert.Same(First, _databases.Current);
        Assert.Equal([First, Third], _databases.All);
    }

    [Fact]
    public async Task A_flow_that_belongs_to_none_has_one_to_go_to_only_while_there_is_one()
    {
        var first = new DatabaseRoot();
        await ElsewhereAsync(first, First);
        var alone = _databases.Current;
        await ElsewhereAsync(new DatabaseRoot(), Second);
        var (among, torn) = (_databases.Current, _databases.IsTorn);

        first.Dispose();

        Assert.Same(First, alone);
        Assert.Null(among);
        Assert.True(torn);
        Assert.Same(Second, _databases.Current);
    }

    [Fact]
    public void A_flow_whose_app_is_disposed_opens_nothing_of_it()
    {
        var app = new DatabaseRoot();
        _databases.Use(app, First);

        app.Dispose();

        Assert.Null(_databases.Current);
        Assert.False(_databases.Any);
    }

    [Fact]
    public async Task A_factory_by_itself_is_the_whole_processs_until_the_next_word()
    {
        await ElsewhereAsync(new DatabaseRoot(), First);
        _databases.Use(Second);
        var elsewhere = await Task.Run(() => _databases.Current, TestContext.Current.CancellationToken);

        Assert.True(_databases.Forget(Second));

        Assert.Same(Second, elsewhere);
        Assert.Same(First, _databases.Current);
    }

    [Fact]
    public async Task The_model_surface_opens_its_flows_app_with_another_alive_and_one_disposed_in_the_middle()
    {
        await using var mine = App("mine");
        Db.Configure(mine);
        await using var other = App("other");
        await using (var gone = App("gone"))
        {
            await Task.Run(() => Db.Configure(other), TestContext.Current.CancellationToken);
            await Task.Run(() => Db.Configure(gone), TestContext.Current.CancellationToken);
        }

        await using var write = Db.CreateContext();
        await using var read = ReadDb.CreateContext();

        Assert.Equal(("mine", "mine"), (write.Database.GetDbConnection().DataSource, read.Database.GetDbConnection().DataSource));
    }

    private Task ElsewhereAsync(DatabaseRoot root, Func<DbContext> factory) =>
        Task.Run(() => _databases.Use(root, factory), TestContext.Current.CancellationToken);

    private static ServiceProvider App(string database)
    {
        var services = new ServiceCollection();
        services.AddRaskData<OneOfSeveralDb>();
        services.AddDbContextFactory<OneOfSeveralDb>(o => o.UseSqlite("Data Source=" + database));
        services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite("Data Source=" + database));
        return services.BuildServiceProvider();
    }

    private sealed class OneOfSeveralDb(DbContextOptions<OneOfSeveralDb> options) : DbContext(options);
}
