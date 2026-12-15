namespace Rask.Cqrs;

/// <summary>
///     Carries an <c>[OffThread]</c> method's call to the page's Web Worker. Implemented by Rask.Wasm and reached through
///     <see cref="RemoteContractRegistry.SendToWorker{TResult}" />, which the interceptor at the call site calls.
/// </summary>
/// <remarks>
///     <para>
///         It keeps the reflection-free promise at the one place it is hardest to keep. The interceptor must hand back
///         a real <c>Task&lt;TResult&gt;</c>, and a transport that knew the result only as a <see cref="System.Type" />
///         would have to build one through <c>MakeGenericType</c>. So the generator emits the call instead, closed over
///         the concrete result type, and the transport never needs to construct a generic.
///     </para>
///     <para>
///         The methods take the <see cref="RemoteContract" /> rather than looking it up, because the generated caller
///         already holds it.
///     </para>
/// </remarks>
internal interface IRemoteDispatch
{
    /// <summary>Sends a call that answers and decodes the answer.</summary>
    /// <typeparam name="TResult">The result type, supplied by the generated caller.</typeparam>
    /// <param name="contract">The call's wire contract.</param>
    /// <param name="message">The carried arguments.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    Task<TResult> Send<TResult>(RemoteContract contract, object message, CancellationToken cancellationToken);

    /// <summary>Sends a call that answers nothing.</summary>
    /// <param name="contract">The call's wire contract.</param>
    /// <param name="message">The carried arguments.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    Task Send(RemoteContract contract, object message, CancellationToken cancellationToken);
}
