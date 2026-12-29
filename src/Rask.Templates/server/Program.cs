using Company.RaskServer.Features.Shared;

// Every battery is on and every setting lives in appsettings.json under "Rask". One whose external piece is not
// configured (an SMTP server, a bucket's keys) stays inert, and the console's System page says so. To set one in
// code instead: app.Configure(c => c.Mail.Configure(o => o.FromName = "Shop")) — see https://rask.sh/docs/guides/configuration/.
RaskApp.Create(args).Run<App>();
