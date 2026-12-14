using Rask.Wire;

namespace Rask.Cqrs;

/// <summary>
///     Everything the <c>[OffThread]</c> worker needs to move one method's call across to it: what to call it on the
///     wire, and how to encode its arguments and its answer — with no reflection at any point. Emitted by the source
///     generator; you do not construct one.
/// </summary>
public sealed class RemoteContract
{
    /// <summary>The CLR type that carries the call's arguments — the key the call is looked up by.</summary>
    public required Type MessageType { get; init; }

    /// <summary>The name the worker looks the call up by: the calling assembly and the method.</summary>
    public required string Name { get; init; }

    /// <summary>The result's CLR type — <c>void</c> for a method that answers nothing.</summary>
    public required Type ResultType { get; init; }

    /// <summary>Encodes the carried arguments for sending.</summary>
    public required RemoteMessageWriter WriteMessage { get; init; }

    /// <summary>
    ///     Decodes the carried arguments, as the worker reads them: every value object in them is made through its rules,
    ///     and a value they refuse is a <see cref="UnprocessableContent" /> naming each field, so the method is given none.
    /// </summary>
    public required RemoteMessageReader ReadMessage { get; init; }

    /// <summary>
    ///     Encodes the method's result. Null when it answers nothing or <see cref="ReturnsFile" /> is true — neither is
    ///     encoded as JSON.
    /// </summary>
    public RemoteResultWriter? WriteResult { get; init; }

    /// <summary>Decodes a received result. Null for the same cases as <see cref="WriteResult" />.</summary>
    public RemoteResultReader? ReadResult { get; init; }

    /// <summary>True when the arguments carry one or more <see cref="RemoteFile" /> values, sent beside the JSON.</summary>
    public bool CarriesFiles { get; init; }

    /// <summary>True when the result is a <see cref="FileDownload" />, sent as bytes rather than as a JSON document.</summary>
    public bool ReturnsFile { get; init; }

    /// <summary>
    ///     Runs the method in the worker with the decoded arguments, boxing the result so the worker, which knows the
    ///     call only as <see cref="object" />, can encode it.
    /// </summary>
    public RemoteLocalInvoker? LocalInvoker { get; init; }
}
