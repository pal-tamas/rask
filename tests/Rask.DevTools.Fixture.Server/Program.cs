using Rask.DevTools.Fixture.Server;
using Rask.Server;

var builder = WebApplication.CreateBuilder(args);
builder.AddRask();

var app = builder.Build();
app.MapRask<App>();
app.Run();
