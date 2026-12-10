using System.Security.Claims;
using System.Text.Json;

namespace Rask.Server.DataMode;

/// <summary>Runs one call the data channel was sent, and says what to answer.</summary>
/// <remarks>
///     Never throws for an answer: an exception is a fault (logged, answered with its reference), a refusal the
///     app's code threw is answered as one, and a cancelled call is answered with nothing.
/// </remarks>
internal delegate ValueTask<DataReply> DataCallHandler(DataCall call);

/// <summary>One call the data channel runs: what it names, what it was sent, and for whom.</summary>
/// <param name="op">The name the call was registered under (a frozen call site's content-hashed id).</param>
/// <param name="args">The values the page sent; valid while the handler runs.</param>
/// <param name="user">The user the channel was opened by.</param>
/// <param name="services">A scope of the call's own, disposed when the handler returns.</param>
/// <param name="cancelled">Trips when the page cancels the call, or its channel ends for good.</param>
internal sealed class DataCall(
    string op, JsonElement args, ClaimsPrincipal user, IServiceProvider services, CancellationToken cancelled)
{
    /// <summary>The name the call was registered under.</summary>
    public string Op { get; } = op;

    /// <summary>The values the page sent (the <c>args</c> member; <c>null</c> when it sent none).</summary>
    public JsonElement Args { get; } = args;

    /// <summary>The user the channel was opened by.</summary>
    public ClaimsPrincipal User { get; } = user;

    /// <summary>A scope of the call's own.</summary>
    public IServiceProvider Services { get; } = services;

    /// <summary>Trips when the page cancels the call, or its channel ends for good.</summary>
    public CancellationToken Cancelled { get; } = cancelled;
}
