using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;
using Rask.Data;

namespace Rask;

/// <summary>
///     Who a locally dispatched request is checked against: the user of the session or request in flight.
/// </summary>
/// <remarks>
///     A singleton that answers from the work in flight rather than a scoped service, so a dispatcher resolved from
///     anywhere — a singleton's included — can ask, and a scope a handler opens for itself is still the user's. The
///     system's work — each tenant's turn of a <c>ForEach</c> over the tenants — is nobody's, and is not checked.
/// </remarks>
internal sealed class DispatchPrincipal : IDispatchPrincipal
{
    /// <inheritdoc />
    public ClaimsPrincipal? Current =>
        SystemWork.IsRunning ? null : Ambient.Services?.GetService<ClaimsPrincipalSource>()?.InFlight;
}
