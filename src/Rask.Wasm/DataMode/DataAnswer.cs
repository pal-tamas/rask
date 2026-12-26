using System.Text.Json;

namespace Rask.Wasm.DataMode;

/// <summary>
///     What a data call answered: the server's <c>reply</c> (a value, a refusal, a fault, or no such call), or the page's
///     own <see cref="Cancelled" /> — the server never answers a cancelled call.
/// </summary>
internal abstract record DataAnswer
{
    private DataAnswer()
    {
    }

    /// <summary>The page stopped waiting.</summary>
    internal static DataAnswer Cancelled { get; } = new Stopped();

    /// <summary>No call by that name: the page was built against another version of the app.</summary>
    internal static DataAnswer NotKnown { get; } = new Unknown();

    /// <summary>The call ran and answers <c>Value</c>, which may be JSON <c>null</c>.</summary>
    internal sealed record Ok(JsonElement Value) : DataAnswer;

    /// <summary>The app's code said no, in a sentence for the person at the screen.</summary>
    internal sealed record Refused(string Kind, string Sentence) : DataAnswer;

    /// <summary>The call failed; <c>Reference</c> is what the server's log line beside the exception carries.</summary>
    internal sealed record Fault(string Reference) : DataAnswer;

    /// <summary>The server has no such call.</summary>
    internal sealed record Unknown : DataAnswer;

    /// <summary>The page cancelled the call.</summary>
    internal sealed record Stopped : DataAnswer;
}
