using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests;

/// <summary>A stand reading whose number a message-less unique index keeps apart.</summary>
public sealed class PlainReading
{
    public int Id { get; set; }

    public string Number { get; set; } = "";
}

/// <summary>The same reading, its index carrying a message.</summary>
public sealed class WordedReading
{
    public int Id { get; set; }

    public string Number { get; set; } = "";
}

public sealed class ReadingContext(DbContextOptions<ReadingContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PlainReading>().HasIndex(r => r.Number).IsUnique();
        modelBuilder.Entity<WordedReading>().HasIndex(r => r.Number).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, "This number is read already.");
    }
}

/// <summary>Counts the commands a context sends.</summary>
public sealed class CommandCount : DbCommandInterceptor
{
    public int Sent { get; private set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Sent++;
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Sent++;
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        Sent++;
        return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }
}

/// <summary>
///     A unique index's message costs a save nothing: the database's index decides, and only its violation is read and
///     worded — so a batch writes with exactly the commands it would send with no message at all, on the hand-wired host
///     that also asks declared rules before a save.
/// </summary>
public sealed class UniqueRuleSaveCostTests : IAsyncLifetime
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly CommandCount _count = new();
    private readonly ServiceProvider _app;

    public UniqueRuleSaveCostTests()
    {
        var connection = _sqlite.ConnectionString;
        var services = new ServiceCollection();
        services.AddRaskEvents();
        services.AddRaskData<ReadingContext>();
        services.AddDeclaredRuleChecks();
        services.AddDbContextFactory<ReadingContext>((sp, o) => o
            .UseSqlite(connection)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>())
            .AddInterceptors(_count));
        _app = services.BuildServiceProvider(validateScopes: true);
    }

    public async ValueTask InitializeAsync()
    {
        await using var context = Open();
        await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _sqlite.Dispose();
    }

    [Fact]
    public async Task A_thousand_rows_under_a_worded_index_send_the_commands_of_a_plain_one()
    {
        var plain = await SentFor(n => new PlainReading { Number = n });

        var worded = await SentFor(n => new WordedReading { Number = n });

        Assert.Equal(plain, worded);
    }

    private async Task<int> SentFor<T>(Func<string, T> row)
        where T : class
    {
        await using var context = Open();
        context.AddRange(Enumerable.Range(0, 1000).Select(i => row($"N-{i}")));
        var before = _count.Sent;

        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        return _count.Sent - before;
    }

    private ReadingContext Open() => _app.GetRequiredService<IDbContextFactory<ReadingContext>>().CreateDbContext();
}
