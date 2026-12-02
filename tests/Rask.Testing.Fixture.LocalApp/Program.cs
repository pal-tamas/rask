using Rask;
using Rask.Testing.Fixture.LocalApp;

RaskApp.Create(args)
    .Configure(c =>
    {
        c.Data.Off();
        c.TimeZone = "Europe/Budapest";
        c.StoredTimes = StoredTimes.Local;
    })
    .Run<App>();
