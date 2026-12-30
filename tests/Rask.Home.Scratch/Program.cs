using Microsoft.EntityFrameworkCore;
using TodoApp;
using Rask;
using Rask.Data;

// A scratch host for the pictures of the design: the database is made anew at each start.
File.Delete("app.db");
var app = RaskApp.Create(args);
app.Services.AddHostedService<Seeds>();
app.Configure(c => c.RunBeforeDatabaseOpens = async services =>
{
    await using var db = await services.GetRequiredService<IDbContextFactory<RaskAppDbContext>>().CreateDbContextAsync();
    await db.Database.EnsureCreatedAsync();
}).Run<App>();
