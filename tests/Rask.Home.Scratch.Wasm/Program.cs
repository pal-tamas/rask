using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Wasm;
using TodoApp;
using Todos;

var host = WasmHostBuilder.CreateDefault();
const string Database = "Data Source=/tmp/todos.db;Pooling=False";
// The table first: the page reads as soon as it is drawn.
await using (var db = new TodosDb(new DbContextOptionsBuilder<TodosDb>().UseSqlite(Database).Options))
{
    await db.Database.EnsureCreatedAsync();
}

host.Services.AddRaskData<TodosDb>();
host.Services.AddDbContextFactory<TodosDb>((sp, o) => o.UseSqlite(Database).AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
host.Services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(Database));
host.Services.AddHostedService<Planted>();
await host.Run<App>();
