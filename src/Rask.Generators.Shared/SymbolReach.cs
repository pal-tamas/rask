namespace Rask.Generators.Shared;

/// <summary>What a symbol of an app is to the browser build: code it compiles, a service it reaches through a frozen call, or code that only runs on the server.</summary>
internal enum SymbolReach
{
    /// <summary>Compiles to the browser as written: a value, a record, a read face's row, a component.</summary>
    Browser,

    /// <summary>
    ///     An app service a component is handed (a class or interface of the app's own): the browser holds a stub, and a call on it is
    ///     frozen and runs on the server.
    /// </summary>
    Service,

    /// <summary>Only runs on the server: from a server-only assembly, or an app type that reaches one.</summary>
    ServerOnly,
}
