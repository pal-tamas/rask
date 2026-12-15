using System.Text;
using System.Text.Json;

namespace Rask.Server.DataMode;

/// <summary>What a call answers: a value, a refusal, a fault, or that the server has no such call.</summary>
internal abstract record DataReply
{
    private DataReply()
    {
    }

    /// <summary>An answer with no value.</summary>
    internal static DataReply Done { get; } = new Ok("null"u8.ToArray());

    /// <summary>An op this server does not have: the page was built against another version of the app.</summary>
    internal static DataReply NotKnown { get; } = new Unknown();

    /// <summary>The value <paramref name="json" /> holds, as it is.</summary>
    internal static DataReply Of(JsonElement json) => new Ok(Encoding.UTF8.GetBytes(json.GetRawText()));

    /// <summary>The call ran and answers <c>Json</c> — one UTF-8 JSON value, written into the reply as it is.</summary>
    internal sealed record Ok(ReadOnlyMemory<byte> Json) : DataReply;

    /// <summary>The app's code said no, in a sentence for the person at the screen.</summary>
    internal sealed record Refused(string Kind, string Sentence) : DataReply;

    /// <summary>The call failed; <c>Reference</c> is what the log line beside the exception carries.</summary>
    internal sealed record Fault(string Reference) : DataReply;

    /// <summary>No call by that name.</summary>
    internal sealed record Unknown : DataReply;
}
