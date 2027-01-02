using Rask;
using Rask.Testing.Fixture.App;

RaskApp.Create(args, builder => builder.Services
        .AddSingleton(new Greeting("Hello from Program.cs"))
        .AddSingleton<Guestbook>())
    .Configure(c =>
    {
        c.Data.Off();
    })
    .MapEndpoints(endpoints =>
    {
        Sessions.Map(endpoints);
        GuestList.Map(endpoints);
    })
    .Run<App>();
