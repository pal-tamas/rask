using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Server.Http;

/// <summary>
///     Makes the HTTP request in progress the work whose services a static call reaches — <c>Current.Service&lt;T&gt;()</c>,
///     <c>Cache.Remember(…)</c> — when nothing more specific (an event, a render, a job) is ambient.
/// </summary>
/// <remarks>
///     Asked last, so it never shadows an event's own scope or a render's session; and it is the request's scope, never
///     the root provider. A live session's socket is not one: its work is the session's, and the session brackets each
///     piece of it with its own services. The accessor's flow is process-wide, so one reader serves every host in the process.
/// </remarks>
internal static class RequestAmbient
{
    private static readonly HttpContextAccessor Accessor = new();

    // Work a request brought and does not wait for: it may outlive the request, whose services end with it.
    private static readonly AsyncLocal<bool> Left = new();

    // Once, as Rask.Server loads: the source reads the flow's request, not a host's, so nothing swaps it.
#pragma warning disable CA2255 // a library module initializer is the point: in place before any request runs
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Init() =>
        Ambient.RequestServices = static () => !Left.Value && Accessor.HttpContext is { WebSockets.IsWebSocketRequest: false } request
            ? request.RequestServices
            : null;

    /// <summary>What is started until the returned scope is disposed is none of the request's, for as long as it runs.</summary>
    internal static Outside Leave() => new(Left);

    internal static void Register(IServiceCollection services) =>
        // Registered, the host stamps each request into the accessor's flow; unregistered, it reads null.
        services.AddHttpContextAccessor();

    /// <summary>The scope <see cref="Leave" /> opens.</summary>
    internal readonly struct Outside : IDisposable
    {
        private readonly AsyncLocal<bool> _left;
        private readonly bool _before;

        public Outside(AsyncLocal<bool> left)
        {
            (_left, _before) = (left, left.Value);
            left.Value = true;
        }

        public void Dispose() => _left.Value = _before;
    }
}
