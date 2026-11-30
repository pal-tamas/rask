// This server renders no pages of its own: the app is the WebAssembly build of Client/, served here beside the
// endpoints its messages travel to and the operator console at /_rask. Every battery is on and every setting
// lives in appsettings.json under "Rask"; one whose external piece is not configured stays inert, and the
// console's System page says so. To set one in code instead:
// app.Configure(c => c.Mail.Configure(o => o.FromName = "Shop")) — see docs/configuration.md.
RaskApp.Create(args).Serve();
