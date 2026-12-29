namespace Rask.Core.Browser;

/// <summary>
///     Connects two browsers directly, so data travels between them and not through your server. You supply the signaling: the
///     offer, the answer and the candidates that two peers trade before they can talk.
/// </summary>
/// <remarks>
///     <para>
///         Inject <see cref="IWebRtc" /> through the constructor, create the connection from <c>OnFirstRender</c>, and dispose of it
///         from <c>OnUnmount</c>, which closes its channels too. The live connection stays in the browser, on a server and in
///         WebAssembly alike. The peers trade an <c>RtcDescription</c> and their <c>RtcIceCandidate</c>s over a channel they already
///         share, a WebSocket, an endpoint or a <c>BroadcastChannel</c>: both are plain records.
///     </para>
///     <list type="bullet">
///         <item><description><c>Listen</c> hands you a list of messages, and <c>OnIceCandidates</c> a list of candidates, never one
///             at a time. A channel delivers only after you call <c>Listen</c>, so call it on every channel.</description></item>
///         <item><description>The handlers of <c>RtcHandlers</c> do not draw the component: call <c>StateHasChanged()</c> when one
///             changes what it shows.</description></item>
///         <item><description><c>AddIceCandidate</c> throws before the remote description is applied: keep the candidates you
///             receive in a list until the offer or the answer is applied.</description></item>
///         <item><description><c>RtcConfiguration.IceServers</c> is empty, which connects peers on one network only. List your own
///             <c>stun:</c> and <c>turn:</c> servers; <c>IceTransportPolicy = "relay"</c> sends everything through
///             TURN.</description></item>
///         <item><description>Hand the connection a camera from a
///             <see href="https://rask.sh/docs/guides/sharing/#gesture-triggers">trigger</see> with <c>conn.AddStream(stream)</c>;
///             the peer's media comes to <c>OnTrack</c>. Adding or removing a stream needs a fresh offer and
///             answer.</description></item>
///     </list>
///     <para>It runs <see href="https://rask.sh/docs/guides/browser-apis/">live among the browser
///     demos</see>, both peers in one page.</para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Expecting messages before <c>Listen</c>, or adding candidates before the remote description.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Call(IWebRtc rtc) : Component, IAsyncDisposable
/// {
///     private IPeerConnection? _conn;
///     private IRtcDataChannel? _chat;
///     private RtcConnectionState _state;
///
///     protected override async Task OnFirstRender()
///     {
///         _conn = await rtc.Create(new RtcConfiguration(), new RtcHandlers
///         {
///             OnIceCandidates = async candidates =>
///             {
///                 foreach (var candidate in candidates)
///                 {
///                     await Signal(candidate);
///                 }
///             },
///             OnConnectionStateChanged = state =>
///             {
///                 _state = state;
///                 StateHasChanged();
///                 return Task.CompletedTask;
///             },
///             OnDataChannel = async channel => await channel.Listen(OnMessages),
///         });
///
///         _chat = await _conn.CreateDataChannel("chat");
///         await _chat.Listen(OnMessages);
///
///         var offer = await _conn.CreateOffer();
///         await _conn.SetLocalDescription(offer);
///         await Signal(offer);
///     }
///
///     // Your own channel to the other peer: a WebSocket, an endpoint, a BroadcastChannel.
///     private static Task Signal(object message) => Task.CompletedTask;
///
///     private Task OnMessages(IReadOnlyList<RtcMessage> batch) => Task.CompletedTask;
///
///     protected override Component? Render() => P[_state.ToString()];
///
///     public async ValueTask DisposeAsync()
///     {
///         if (_conn is not null)
///         {
///             await _conn.DisposeAsync();   // closes its channels too
///         }
///     }
/// }
///     ]]></code>
/// </example>
public interface IWebRtc
{
    /// <summary>Whether the browser supports WebRTC (<c>window.RTCPeerConnection</c>).</summary>
    ValueTask<bool> IsSupported();

    /// <summary>
    ///     Creates a peer connection. Dispose it to close the connection and every channel on it.
    /// </summary>
    /// <param name="config">ICE servers and transport policy.</param>
    /// <param name="handlers">The callbacks the browser pushes into.</param>
    ValueTask<IPeerConnection> Create(RtcConfiguration config, RtcHandlers handlers);
}
