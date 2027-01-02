using System.Text.Json;
using System.Text.Json.Serialization;
using Rask.Core.Components;

namespace Rask.Core.Browser;

/// <summary>
///     The JSON metadata of the browser types Rask writes by hand, generated so that a trimmed app needs no reflection for them, one context each: a value
///     names its own (<see cref="JsonWireAttribute" />), and a call that writes JSON by itself names it there. Web defaults (camelCase, case-insensitive)
///     match what JavaScript sends.
/// </summary>
internal static partial class BrowserJson
{
    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(ShareData))]
    internal sealed partial class ShareDataJson : JsonSerializerContext;

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(GesturePayload))]
    internal sealed partial class GesturePayloadJson : JsonSerializerContext;

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(GestureMediaConstraints))]
    internal sealed partial class GestureMediaConstraintsJson : JsonSerializerContext;

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(PublicKeyCredentialCreationOptions))]
    internal sealed partial class PublicKeyCredentialCreationOptionsJson : JsonSerializerContext;

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(PublicKeyCredentialRequestOptions))]
    internal sealed partial class PublicKeyCredentialRequestOptionsJson : JsonSerializerContext;

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(AttestationResult))]
    internal sealed partial class AttestationResultJson : JsonSerializerContext;

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(AssertionResult))]
    internal sealed partial class AssertionResultJson : JsonSerializerContext;

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(RtcConfiguration))]
    internal sealed partial class RtcConfigurationJson : JsonSerializerContext;

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(RtcDescription))]
    internal sealed partial class RtcDescriptionJson : JsonSerializerContext;

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(RtcIceCandidate))]
    [JsonSerializable(typeof(RtcIceCandidate[]))]
    internal sealed partial class RtcIceCandidateJson : JsonSerializerContext;

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(RtcDataChannelOptions))]
    internal sealed partial class RtcDataChannelOptionsJson : JsonSerializerContext;

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(RtcMessageWire))]
    [JsonSerializable(typeof(RtcMessageWire[]))]
    internal sealed partial class RtcMessageWireJson : JsonSerializerContext;

    // What an app reads from a script of its own by these types, without a context of its own.
    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(Dictionary<string, string>))]
    [JsonSerializable(typeof(Dictionary<string, string[]>))]
    internal sealed partial class TextMapsJson : JsonSerializerContext;
}
