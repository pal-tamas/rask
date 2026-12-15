namespace Rask.Server.DataMode;

/// <summary>Runs one call the data channel was sent, and says what to answer.</summary>
/// <remarks>
///     Never throws for an answer: an exception is a fault (logged, answered with its reference), a refusal the
///     app's code threw is answered as one, and a cancelled call is answered with nothing.
/// </remarks>
internal delegate ValueTask<DataReply> DataCallHandler(DataCall call);
