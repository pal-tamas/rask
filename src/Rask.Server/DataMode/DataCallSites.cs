using System.ComponentModel;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Server.DataMode;

/// <summary>
///     Registers a frozen call site's server half with the data channel, for the generated code: not an API to write
///     against. An app never names a call.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class DataCallSites
{
    /// <summary>Registers the call <paramref name="op" />: what a page's <c>call</c> or <c>query</c> naming it runs.</summary>
    /// <param name="services">The app's services.</param>
    /// <param name="op">The call site's content-hashed id, as the page sends it.</param>
    /// <param name="writes">
    ///     Whether the call writes: a write runs after the writes sent before it and once per key; a read runs beside
    ///     everything, after the writes sent before it.
    /// </param>
    /// <param name="run">
    ///     Runs the call: its arguments, the channel's user, a scope of its own and the call's cancellation, answering
    ///     one UTF-8 JSON value. A refusal it throws is answered as one; any other exception is a fault.
    /// </param>
    /// <returns><paramref name="services" />.</returns>
    public static IServiceCollection Register(
        IServiceCollection services,
        string op,
        bool writes,
        Func<JsonElement, ClaimsPrincipal, IServiceProvider, CancellationToken, ValueTask<ReadOnlyMemory<byte>>> run)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(op);
        ArgumentNullException.ThrowIfNull(run);
        return services.AddDataCall(op, writes ? DataCallKind.Write : DataCallKind.Read, async call =>
            new DataReply.Ok(await run(call.Args, call.User, call.Services, call.Cancelled).ConfigureAwait(false)));
    }
}
