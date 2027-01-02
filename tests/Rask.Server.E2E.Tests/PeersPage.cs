using Microsoft.JSInterop;
using Rask.Core;
using Rask.Core.Browser;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>Two peers of one page that talk to each other over WebRTC, whose script comes with the first call. The browser host draws it too.</summary>
public sealed partial class PeersPage(IWebRtc rtc) : Component
{
    private readonly List<string> _heard = [];
    private readonly List<(Func<IPeerConnection?> To, RtcIceCandidate Candidate)> _early = [];
    private IPeerConnection? _caller;
    private IPeerConnection? _callee;
    private bool _described;
    private string _said = "idle";

    protected override Component? Render() =>
    [
        P.Id("said")[_said],
        P.Id("heard")[string.Join(" ", _heard)],
        Button.Id("talk").OnClick(Talk)["Talk"]
    ];

    private async Task Talk()
    {
        try
        {
            // Asked before either answer is awaited: the second waits for the same script, and comes second.
            var supported = rtc.IsSupported();
            var calling = rtc.Create(new RtcConfiguration(), new RtcHandlers { OnIceCandidates = found => Deliver(found, () => _callee) });
            _said = await supported ? "supported" : "not supported";
            _caller = await calling;
            _callee = await rtc.Create(new RtcConfiguration(), new RtcHandlers
            {
                OnIceCandidates = found => Deliver(found, () => _caller),
                OnDataChannel = channel => channel.Listen(Hear).AsTask(),
            });
            var chat = await _caller.CreateDataChannel("chat");
            await Describe();
            foreach (var word in (string[])["one", "two", "three"])
            {
                await SendOnceOpen(chat, word);
            }
        }
        catch (JSException refused)
        {
            _said = refused.Message;
        }
    }

    private async Task Describe()
    {
        var offer = await _caller!.CreateOffer();
        await _caller.SetLocalDescription(offer);
        await _callee!.SetRemoteDescription(offer);
        var answer = await _callee.CreateAnswer();
        await _callee.SetLocalDescription(answer);
        await _caller.SetRemoteDescription(answer);
        _described = true;
        foreach (var (to, candidate) in _early.ToArray())
        {
            await to()!.AddIceCandidate(candidate);
        }
    }

    // A channel opens when the peers have found each other, which the browser says in no order of its own.
    private static async Task SendOnceOpen(IRtcDataChannel chat, string word)
    {
        for (var tries = 0; ; tries++)
        {
            try
            {
                await chat.Send(word);
                return;
            }
            catch (JSException) when (tries < 200)
            {
                await Task.Delay(50);
            }
        }
    }

    private async Task Deliver(IReadOnlyList<RtcIceCandidate> found, Func<IPeerConnection?> to)
    {
        if (!_described || to() is not { } peer)
        {
            _early.AddRange(found.Select(candidate => (to, candidate)));
            return;
        }

        foreach (var candidate in found)
        {
            await peer.AddIceCandidate(candidate);
        }
    }

    private Task Hear(IReadOnlyList<RtcMessage> messages)
    {
        _heard.AddRange(messages.Select(message => message.Text ?? ""));
        StateHasChanged();
        return Task.CompletedTask;
    }
}
