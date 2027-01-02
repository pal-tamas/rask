namespace Rask.Storage;

/// <summary>The deploy's path base, as the Rask host published it, read without referencing <c>Rask.Core</c>.</summary>
/// <remarks>
/// <para>
/// A server or WebAssembly host sets <c>LiveOptions.PathBase</c>, which also publishes the normalized value as
/// <see cref="AppContext" /> data under <see cref="DataName" />. Reading it from there instead of from the Core class is
/// what lets this package start on the SPA and meta lanes, where no copy of Rask.Core exists (#1086).
/// </para>
/// <para>
/// Read on every use rather than captured, so a host that sets its path base after the storage services are registered
/// is still honoured — and, once a host keeps a path base of its own, through the reader Core publishes beside it, so a
/// file URL carries the path base of the host whose work asks. Absent — a lane with no Rask host, or a host
/// with no path base — it is empty, which is what an app served at the root wants.
/// </para>
/// </remarks>
internal static class RaskPathBase
{
    /// <summary>The name Rask.Core publishes it under (<c>LiveOptions.PathBaseDataName</c>).</summary>
    internal const string DataName = "Rask.PathBase";

    /// <summary>The name Rask.Core publishes the reader of the work in progress's path base under, once hosts keep their own.</summary>
    internal const string ReaderDataName = DataName + ".Reader";

    internal static string Current =>
        AppContext.GetData(ReaderDataName) is Func<string> reader ? reader() : AppContext.GetData(DataName) as string ?? "";
}
