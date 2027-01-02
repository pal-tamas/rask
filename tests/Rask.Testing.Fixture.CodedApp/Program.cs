using Rask;
using Rask.Server;
using Rask.Testing.Fixture.CodedApp;
using Rask.Values;

// Every setting in code, as a hand-wired host names them: the language, the zone and how moments are stored.
var builder = WebApplication.CreateBuilder(args);
builder.AddRask(culture: Culture.Hu, timeZone: "Europe/Budapest", storedTimes: StoredTimes.Local);

var app = builder.Build();
app.MapRask<App>();
app.Run();
