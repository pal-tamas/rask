using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace Rask.Server.DataMode;

/// <summary>What a data-mode hello asks for.</summary>
/// <param name="Session">The channel to come back to, when the page had one.</param>
/// <param name="Proof">The page cookie, echoed: the antiforgery half of the own-page proof.</param>
/// <param name="Contract">The contract the page was built against.</param>
/// <param name="Limit">The largest frame the page wants, in bytes; null for the server's choice.</param>
internal readonly record struct DataHello(string? Session, string? Proof, string? Contract, long? Limit)
{
    /// <summary>Whether a socket's hello asks for the data channel.</summary>
    public static bool Asks(JsonElement hello) =>
        hello.TryGetProperty("mode"u8, out var mode)
        && mode.ValueKind == JsonValueKind.String
        && mode.ValueEquals(Rask.Core.Live.DataModeWire.Mode);

    /// <summary>A socket's hello: <c>{"type":"hello","mode":"data","session","proof","contract","limit"}</c>.</summary>
    public static DataHello Of(JsonElement hello) =>
        new(Text(hello, "session"), Text(hello, "proof"), Text(hello, "contract"), Number(hello, "limit"));

    /// <summary>An HTTP stream's hello, as its headers say it.</summary>
    public static DataHello Of(HttpRequest request) =>
        new(Header(request, DataChannel.SessionHeader), request.Headers[DataChannel.ProofHeader].ToString(),
            Header(request, DataChannel.ContractHeader),
            long.TryParse(request.Headers[DataChannel.LimitHeader].ToString(), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var limit) ? limit : null);

    private static string? Header(HttpRequest request, string name) =>
        request.Headers[name].ToString() is { Length: > 0 } value ? value : null;

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long? Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n) ? n : null;
}
