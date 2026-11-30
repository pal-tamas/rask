// Namespaces every file in this app sees without a `using` of its own. `Rask` is the framework's front door:
// the UI kit (`Ui.Button`, `Ui.Color`) and everything else a page reaches for by name. `Rask.Markup` is
// every element and markup primitive, so `Div[…]` reads the same in a helper class as in a component.
global using Rask;
global using static Rask.Markup;

// Your batteries, by name: Cache.Remember(…), Mail.Send(…), Jobs.Enqueue(…), Files.Save(…).
global using Rask.Cqrs;
global using Rask.Querying;
// rask:if data
global using Rask.Background;
// rask:end
global using Rask.Mailing;
global using Rask.Caching;
global using Rask.Storage;
global using Rask.Logging;
