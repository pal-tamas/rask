<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Wasm

The Rask browser host: runs a Rask app's C# components client-side on .NET WebAssembly, with the client halves of the batteries — the mediator and query cache, remote dispatch, accounts, validation and the component kit — on by default. Ships the JS boot scripts, the page shell, and the MSBuild integration that stages them into the published bundle — and, opted in, prerenders every route to static HTML with a sitemap.xml at publish, so a static host serves real pages to visitors and crawlers. Depends on Rask, the shared core.

An app that runs in the browser alone. The pages are the same components as on a server; what they need from outside comes over HTTP, and the app is published as plain files.

```cs
// Program.cs
var host = WasmHostBuilder.CreateDefault();
await host.Run<App>();
```

`rask new Shop --template wasm` writes it. There is no database and no account in the browser, so data and sign-in are another server's. When that server is yours, [it can serve the app too](https://rask.sh/docs/spa/).

`dotnet publish -c Release` writes the files. Put them on any static host, and have it serve `index.html` for an address it has no file for. Under a folder, as on GitHub Pages, publish with `-p:RaskPathBase=/shop`. [Pages written at publish](https://rask.sh/docs/prerendering/) are there to read before the app has loaded.

## Faster code, a larger download

`dotnet publish -c Release -p:RaskWasmAot=true` compiles the app to WebAssembly ahead of time. It takes the workload `wasm-tools` and several minutes. Then a type of your own in a form is registered once as the app starts, with `RaskBinding.RegisterParsable<Sku>()`, and a type you read as JSON is named in a `JsonSerializerContext`.

## The common mistake

A key or a password in `wwwroot/appsettings.json`. The whole app is sent to the reader, its settings too: what is secret stays on a server.

## Install

```sh
dotnet add package Rask.Wasm
```

The whole guide: https://rask.sh/docs/wasm/
