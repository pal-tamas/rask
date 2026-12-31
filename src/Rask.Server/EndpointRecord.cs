using System.Diagnostics;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;

namespace Rask.Server;

// Which endpoints a test run asked for, for Rask.Testing's Pressed.Never: routing itself says each match, to whoever
// listens, so nothing stands in the way of a request. Only a test process calls Keep, by name: Rask.Testing references
// no server.
internal static class EndpointRecord
{
    private const string Listener = "Microsoft.AspNetCore";
    private const string Matched = "Microsoft.AspNetCore.Routing.EndpointMatched";

    public static void Keep()
    {
        if (HandlerRecord.Active is not { } record)
        {
            return;
        }

        record.Mapped = Mapped;
        DiagnosticListener.AllListeners.Subscribe(new Listeners(record));
    }

    private static IEnumerable<(string Address, MethodInfo Handler)> Mapped(IServiceProvider services) =>
        services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Select(static endpoint => (Endpoint: endpoint, Handler: endpoint.Metadata.GetMetadata<MethodInfo>()))
            .Where(static mapped => mapped.Handler is not null)
            .Select(static mapped => (Address(mapped.Endpoint), mapped.Handler!));

    private static string Address(RouteEndpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
        return $"{(methods.Count == 0 ? "ANY" : string.Join(',', methods))} /{endpoint.RoutePattern.RawText?.TrimStart('/')}";
    }

    private sealed class Listeners(HandlerRecord record) : IObserver<DiagnosticListener>
    {
        // Every other event stays off: the host would open an activity per request for a listener that wants its own.
        public void OnNext(DiagnosticListener value)
        {
            if (value.Name.Equals(Listener, StringComparison.Ordinal))
            {
                value.Subscribe(new Matches(record), static name => name.Equals(Matched, StringComparison.Ordinal));
            }
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }
    }

    private sealed class Matches(HandlerRecord record) : IObserver<KeyValuePair<string, object?>>
    {
        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Value is HttpContext context && context.GetEndpoint() is RouteEndpoint endpoint)
            {
                record.Asked(Address(endpoint));
            }
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }
    }
}
