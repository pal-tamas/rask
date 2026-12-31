using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Site.Home;
using Rask.Wasm;
using Todos;

var host = WasmHostBuilder.CreateDefault();
// Every tab has a file of its own, gone with it, and so has the publish, which draws the page once.
var file = Path.Combine(Path.GetTempPath(), $"todos-{Environment.ProcessId}.db");
File.Delete(file);
var source = $"Data Source={file};Pooling=False";
host.Services.AddRaskData<TodosDb>();
host.Services.AddDbContextFactory<TodosDb>((sp, o) => o.UseSqlite(source).AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
host.Services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(source));

// The table and its two rows first: the page reads as soon as it is drawn.
await using (var db = new TodosDb(new DbContextOptionsBuilder<TodosDb>().UseSqlite(source).Options))
{
    await db.Database.EnsureCreatedAsync();
}

await using var planting = host.Services.BuildServiceProvider();
if (!OperatingSystem.IsBrowser())
{
    // In the browser the host does this as it starts. As the page is published nothing starts, and the page still reads its rows.
    Db.Configure(planting);
}

using (Db.UseScope(planting))
{
    var done = await Todo.Create(Title.Create("Water the plants"));
    await Todo.Complete(done.Id);
    await Todo.Create(Title.Create("Call grandma"));
}

await host.Run<App>();
