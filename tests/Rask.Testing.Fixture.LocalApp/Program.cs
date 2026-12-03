using Rask;
using Rask.Testing.Fixture.LocalApp;

// Every setting is in appsettings.json: the language, the zone and how moments are stored.
RaskApp.Create(args)
    .Configure(c => c.Data.Off())
    .Run<App>();
