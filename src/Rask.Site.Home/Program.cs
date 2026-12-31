using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Site.Home;
using Rask.Wasm;

// Every tab has a file of its own, gone with it, and so has the publish, which draws the page once.
var file = Path.Combine(Path.GetTempPath(), $"todos-{Environment.ProcessId}.db");
FirstRows.WriteTo(file);

var host = WasmHostBuilder.CreateDefault();
var source = $"Data Source={file};Pooling=False";
host.Services.AddRaskData<TodosDb>();
host.Services.AddDbContextFactory<TodosDb>((sp, o) => o.UseSqlite(source).AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
host.Services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(source));

if (!OperatingSystem.IsBrowser())
{
    // The browser's host does this as it starts. As a page is published nothing starts, and the page still reads its rows.
    Db.Configure(host.Services.BuildServiceProvider());
}

await host.Run<App>();
