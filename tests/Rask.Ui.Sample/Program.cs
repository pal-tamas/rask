using Parcels;
using Rask;
using Rask.Server;

// The app as RaskApp hosts it, or wired by hand over one of two roots that write the document's head themselves: one page either way.
if (args is ["by-hand", var root, ..])
{
    var builder = WebApplication.CreateBuilder(args[2..]);
    builder.AddRask();
    var app = builder.Build();
    app.UseStaticFiles();
    _ = root switch
    {
        "own-head" => app.MapRask<OwnHeadApp>(),
        "own-head-plain-link" => app.MapRask<PlainLinkApp>(),
        _ => app.MapRask<App>(),
    };
    app.Run();
}
else
{
    RaskApp.Create(args).Configure(c => c.Data.Off()).Run<App>();
}
