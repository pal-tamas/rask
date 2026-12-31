using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Todos;

namespace Rask.Site.Home;

/// <summary>The page begins with a database made beforehand (home.db): it has to be the one the model would make today.</summary>
public sealed class ReadyDatabaseTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rask-home-").FullName;

    [Fact]
    public async Task The_ready_database_is_the_one_the_model_makes()
    {
        var made = Path.Combine(_folder, "made.db");
        var kept = Path.Combine(_folder, "kept.db");
        await MakeAsync(made);
        if (string.Equals(Environment.GetEnvironmentVariable("RASK_UPDATE_GOLDEN"), "1", StringComparison.Ordinal))
        {
            File.Copy(made, KeptFile(), overwrite: true);
        }

        FirstRows.WriteTo(kept);

        Assert.Equal(Read(made, "select sql from sqlite_master where sql is not null order by name"), Read(kept, "select sql from sqlite_master where sql is not null order by name"));
        Assert.Equal(["Water the plants|1", "Call grandma|0"], Read(kept, "select title || '|' || done from todos order by id"));
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static async Task MakeAsync(string file)
    {
        var source = $"Data Source={file};Pooling=False";
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskData<TodosDb>();
        services.AddDbContextFactory<TodosDb>((sp, o) => o.UseSqlite(source).AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
        await using var provider = services.BuildServiceProvider();
        await using (var db = await provider.GetRequiredService<IDbContextFactory<TodosDb>>().CreateDbContextAsync())
        {
            await db.Database.EnsureCreatedAsync();
        }

        using var here = Db.UseScope(provider);
        var done = await Todo.Create(Title.Create("Water the plants"));
        await Todo.Complete(done.Id);
        await Todo.Create(Title.Create("Call grandma"));
    }

    private static List<string> Read(string file, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var rows = command.ExecuteReader();
        var all = new List<string>();
        while (rows.Read())
        {
            all.Add(rows.GetString(0));
        }

        return all;
    }

    private static string KeptFile([CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "Rask.Site.Home", "home.db");
}
