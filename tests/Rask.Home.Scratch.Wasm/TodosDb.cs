using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Todos;

namespace TodoApp;

public sealed class TodosDb(DbContextOptions<TodosDb> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Todo>();
        base.OnModelCreating(modelBuilder);
    }
}

/// <summary>The two todos a visitor finds.</summary>
internal sealed class Planted : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var title in new[] { "Water the plants", "Call grandma" })
        {
            await Todo.Create(Title.Create(title));
        }

        var first = (await Todo.OrderBy(t => t.Id))[0];
        await Todo.Tick(first.Id, true);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
