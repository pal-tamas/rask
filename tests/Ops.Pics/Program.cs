using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Rask; using Rask.Caching; using Rask.Core; using Rask.Dashboard; using Rask.Dashboard.Tests; using Rask.Jobs; using Rask.Mailing; using Rask.Outbox; using Rask.Server; using Rask.Storage;
var file = Path.Combine(Path.GetTempPath(), "ops-pics-" + Environment.ProcessId + ".db");
var b = WebApplication.CreateBuilder(args);
b.AddRask();
b.Services.AddDbContextFactory<PicsDb>(o => o.UseSqlite("Data Source=" + file));
b.Services.AddRaskJobs<PicsDb>(); b.Services.AddRaskOutbox<PicsDb>(); b.Services.AddRaskMail<PicsDb>(o => o.From = "ops@example.com"); b.Services.AddRaskCache<PicsDb>();
b.Services.AddRaskStorage<PicsDb>(o => o.Disk.Root = Path.GetTempPath() + "/ops-pics");
b.Services.AddRaskDashboard<PicsDb>(o => o.Actions = RaskDashboardActions.Safe | RaskDashboardActions.Destructive);
foreach (var s in b.Services.Where(d => d.ServiceType == typeof(IHostedService) && (d.ImplementationType ?? d.ImplementationFactory?.Method.ReturnType)?.Namespace is "Rask.Jobs" or "Rask.Mailing" or "Rask.Outbox" or "Rask.Caching" or "Rask.Storage").ToList()) b.Services.Remove(s);
var app = b.Build();
using (var db = app.Services.GetRequiredService<IDbContextFactory<PicsDb>>().CreateDbContext())
{
    db.Database.EnsureCreated();
    var now = DateTime.UtcNow;
    for (var i = 0; i < 14; i++) db.Add(QueueRowBuilder.Job(now.AddMinutes(-3 * i), processedAt: i % 2 == 0 ? now.AddMinutes(-2 * i) : null));
    db.Add(QueueRowBuilder.DeadLetter(now.AddHours(-5), 40, "System.Net.Http.HttpRequestException: The bank does not answer.\n   at Shop.Rates.Load()\n   at Shop.NightlyRates.Run()"));
    db.Add(QueueRowBuilder.DeadLetter(now.AddHours(-9), 40, "System.TimeoutException: 30 s passed."));
    db.Add(QueueRowBuilder.Job(now.AddMinutes(12), attempts: 2, error: "System.IO.IOException: busy"));
    db.Add(QueueRowBuilder.Running(now.AddMinutes(-1), now.AddMinutes(4), "reports"));
    foreach (var e in db.ChangeTracker.Entries()) { var at = e.Property("RunAt").CurrentValue!; e.Property("CreatedAt").CurrentValue = at; }
    db.SaveChanges();
}
app.Logger.LogWarning("The printer in the yard has not answered for 10 minutes.");
app.MapRask<Home>();
app.Run();
public sealed class PicsDb(DbContextOptions<PicsDb> o) : DbContext(o)
{
    protected override void OnModelCreating(ModelBuilder m) { m.AddRaskJobs(); m.AddRaskOutbox(); m.AddRaskMail(); m.AddRaskCache(); m.AddRaskStorage(); }
}
public sealed partial class Home : Component { protected override Component? Render() => Markup.H1["Home"]; }
