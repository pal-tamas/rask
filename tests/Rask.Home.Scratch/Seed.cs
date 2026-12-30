using Todos;

namespace TodoApp;

internal static class Seed
{
    public static async Task Plant()
    {
        foreach (var title in new[] { "Water the plants", "Call grandma" })
        {
            await Todo.Create(Title.Create(title));
        }

        var first = (await Todo.OrderBy(t => t.Id))[0];
        await Todo.Tick(first.Id, true);
    }
}

internal sealed class Seeds(IServiceProvider services) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(500, stoppingToken);
        await using var scope = services.CreateAsyncScope();
        await Seed.Plant();
    }
}
