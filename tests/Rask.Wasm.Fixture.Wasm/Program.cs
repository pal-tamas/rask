using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Auth.Client;
using Rask.Cqrs;
using Rask.Data;
using Rask.Wasm;
using Rask.Wasm.Fixture.Wasm;

// Who is signed in comes from the host's /api/auth/me, as a Rask.Auth server answers it.
var host = WasmHostBuilder.CreateDefault();
host.Services.AddRaskAuthClient();

// English and Hungarian, and the app's own validation messages the .NET 11 way: its shared resources,
// Messages/ValidationMessages.hu.resx, named in AddValidation's LocalizerProvider.
host.UseCulture(c =>
{
    c.SupportedCultures.Add("en");
    c.SupportedCultures.Add("hu");
});
// English first, whose home region (the US) keeps several zones: the app names its own, the runner's.
host.UseTimeZone("UTC");
host.Services.AddLocalization(o => o.ResourcesPath = "Messages");
host.Services.AddValidation(o => o.LocalizerProvider = static (_, factory) => factory.Create(typeof(ValidationMessages)));

// Rask.Data over a SQLite file in the tab's in-memory file system (nothing is kept across a reload, and nothing needs to
// be): the interceptors, NotesDb named as the context Note.Create writes through, and a context of its own for the read
// faces (Note.OrderByDescending(…)). Pooling off, as a single-threaded tab wants.
const string Database = "Data Source=/tmp/fixture-data.db;Pooling=False";
host.Services.AddRaskData<NotesDb>();
host.Services.AddDbContextFactory<NotesDb>((sp, o) => o
    .UseSqlite(Database)
    .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
host.Services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(Database));
host.Services.AddRaskCqrs();
host.Services.AddSingleton<NotesReady>();
host.Services.AddHostedService<NotesDatabase>();

await host.Run<App>();
