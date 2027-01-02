using System.Text.Json.Serialization;

namespace Rask.Web;

/// <summary>A record of the web's that is handed over: it names the JSON context that writes it, so the trimmer keeps the metadata of the types an app really uses.</summary>
internal interface IWired
{
    /// <summary>The context that knows it and what is in it.</summary>
    JsonSerializerContext Wire { get; }
}
