<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Spa.Hosting

ASP.NET Core host for a Rask WebAssembly app written in C#, or any other built single-page app. `app.MapRaskSpa()` serves the build output with correct MIME types, cache headers that follow what the build guarantees, precompressed siblings and a SPA fallback that still 404s a missing asset. A referenced WebAssembly client is published by the build and served with hot reload under `rask dev`. Depends on nothing else in Rask.

Serves an app that runs in the browser from the server that answers its API. One publish holds both, and every address the server does not know opens the app.

```csharp
using Microsoft.AspNetCore.Builder;
using Rask.Spa.Hosting;

public static class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddRaskSpaHost();

        var app = builder.Build();
        app.MapGet("/api/time", () => Clock.Now);
        app.MapRaskSpa();
        app.Run();
    }
}
```

A client whose `Program.cs` stands in `Client/` of the server's project is built with it, and `RaskApp.Create(args).Serve()` is all the server's program says: it runs what `Run<App>()` runs, without drawing pages itself.

Your own endpoints win, whichever side of the call they are mapped on. A file that is missing is a 404 and never the app's page, so a bad address shows as one. Files named by their content are kept in the browser for good, and `index.html` never, so a deploy is seen at the next visit. A `.br` beside a file is sent in its place.

To keep the app away from an address, say so in code: `app.MapRaskSpa(configure: o => o.ExcludeFromFallback = http => http.Request.Path.StartsWithSegments("/reports"))`. `pathBase: "/app"` serves it under a prefix.

## The common mistake

A client in a project of its own that the server references like a library. Add `ReferenceOutputAssembly="false"` and `SkipGetTargetFrameworkProperties="true"` to the reference: the server needs its files, not its code.

## Settings

In `appsettings.json`, or in the environment with `__` for each colon: `Rask__Spa__IndexFileName`.

| `Rask:Spa` | Default | |
|---|---|---|
| `IndexFileName` | `"index.html"` | The bundle's entry document, served for every client-side route. |
| `ImmutablePathPrefixes` |  | Request-path prefixes whose contents the bundler content-hashes, and which may therefore be cached for ever. |
| `ServePrecompressed` | `true` | Whether to serve a `.br`/`.gz` sibling when one sits next to the requested file. Costs nothing when the bundler emits none. |

## Install

```sh
dotnet add package Rask.Spa.Hosting
```

The whole guide: https://rask.sh/docs/spa/
