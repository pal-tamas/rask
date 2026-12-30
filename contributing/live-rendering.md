# Live rendering & the diff codec

How a Rask app stays live after first paint, and how it ships the smallest
possible payload on every state change.

For what happens *before* that first paint — waiting for a page's async data, deciding whether the
page needs a live connection at all, and what status and cache headers the response carries — see
[Render modes](https://rask.sh/docs/guides/render-modes/). This document picks up once a session exists.

It expands the *live diff runtime* line of the [framework map](framework-map.md) with code
grounding. File references point at `src/Rask.Core/Live/`, `src/Rask.Server/`, and
`src/Rask.Wasm/`.

## Big picture: one component model, two transports

You write components once. The render walk, the frame stream, and the diff codec
all live in `Rask.Core` and are shared verbatim. Only the *transport* — how a
re-render reaches the browser DOM — differs by host:

```
                         Component tree (shared Rask.Core)
                                     │
                       HtmlSerializer.Serialize(...)
                                     │
              ┌──────────────────────┴──────────────────────┐
              │ HTML string                  RenderFrame stream │
              │ (StringBuilder)              (FrameWriter, parallel) │
              └──────────────────────┬──────────────────────┘
                                     │
                          FrameDiffer.Diff → List<EditOp>
                                     │
            ┌────────────────────────┴────────────────────────┐
            │ Server                              WASM         │
            │ LiveSession over a WebSocket        WasmLiveSession over JSImport/JSExport │
            │ (src/Rask.Server/LiveSession.cs)    (src/Rask.Wasm/WasmLiveSession.cs)     │
            └────────────────────────┬────────────────────────┘
                                     │
                  rask.js / rask.wasm.js → applyDiff / morph the DOM
```

- **Server** (`Rask.Server`): the runtime `<script>` opens a WebSocket. Inbound
  event-handler messages are dispatched in `LiveSession`; each render produces a
  payload that's pushed back down the socket.
- **WASM** (`Rask.Wasm`): there is no socket. `WasmLiveSession` is driven through
  `[JSImport]`/`[JSExport]` boundaries declared in `JSInterop.cs`. JS calls
  `[JSExport] Dispatch(byte[] json)` to deliver an event; .NET pushes the
  resulting payload back with the `[JSImport("applyRender")] ApplyRender(Span<byte>)`
  import, marshalled as a `MemoryView` — a zero-copy view over the session's write
  buffer that the JS side reads synchronously, so the result is *pushed*, not returned
  (see the comments in `JSInterop.cs`).

### The runtime `<script>` is auto-injected

`HtmlSerializer` injects the runtime as the **last child of `<body>`** — nothing in
the component tree places it. On serializing the `</body>` close it resolves the
host-registered `IRaskRuntimeScript` from DI and serializes its tag inline
(`HtmlSerializer.cs`, `CloseShellElement`):

```csharp
if (string.Equals(tagName, "body", StringComparison.Ordinal))
{
    live.BodyWritten = true;
    if (live.Services?.GetService<IRaskRuntimeScript>() is { } runtime)
    {
        AppendRuntimeScript(runtime, html);
    }
}
```

It is emitted **inline on every render** (not via a post-process sentinel) so its
bytes are stable across renders — the diff codec therefore never emits ops for it.
On **WASM no `IRaskRuntimeScript` provider is registered** (the runtime boots from
the page shell / `main.js`), so nothing is injected there.

## Data mode: the page's calls on the same connection

A browser-rendered page (WASM) still needs the server for what it cannot run itself: a read face, an entry, a
server-only service. Those calls travel on the **same live endpoints** a Server page uses — the WebSocket at
`/rask/ws`, or the SSE+POST fallback at `/_rask/stream` + `/_rask/send` — in *data mode*: no render tree, no diff,
only calls and their answers. The code is `src/Rask.Server/DataMode/` (server), `src/Rask.Wasm/DataMode/DataChannelClient.cs`
(client, C# beside the page it serves; the browser only sends and delivers the text; the header names both ends read are
`Rask.Core.Live.DataModeWire`) and `RaskEndpointExtensions.DataChannel.cs` (the endpoints). It is infrastructure: no app names a call. The
frozen call sites (a later step) register their handlers through `DataCallSites.Register(services, op, writes, run)`,
a public type hidden from completion (`[EditorBrowsable(Never)]`) for the generated code only; inside Rask the same
seam is `DataChannelServices.AddDataCall(op, kind, handler)`.

**Opening.** A socket sends `{"type":"hello","mode":"data","proof":…,"contract":…,"session"?:…,"limit"?:…}`; a stream
sends the same as headers (`Rask-Mode: data`, `rask-page`, `Rask-Contract`, `Rask-Session`, `Rask-Limit`). The server
answers `{"type":"ready","session":…,"contract":…}` (a stream adds `generation` and `limit`, as its `stream` frame does).
`session` names the data channel; the next hello sends it back to find the same channel — its running calls and its
user — after a dropped connection. A channel outlives its connection by `SessionGracePeriod`; then it goes and its
reads are cancelled. One connection drives a channel: a newer one takes it over and the older is ended.

**Capacity and drain.** A data channel counts as a live session: a new one takes a `MaxSessions` slot, and is refused
(`capacity`: the socket closed as a policy violation, the stream ended with that reason) when the host is full or
draining; coming back to one's own channel takes no new slot; an expired channel hands its slot back (counted as an
eviction). A stopping host lets the channels' running calls finish, then ends their connections as going away
(`server-shutdown`), so the page reconnects to the next host and sends what it holds again.

**Own page only (W7).** The channel answers only a page this host served: the request says it comes from this origin
(`Origin`, `Referer` or `Sec-Fetch-Site`, and none of them another site), it carries the page cookie (`rask-page`), and
the hello echoes that cookie — the same double submit `OwnPage` asks of Rask's own `/api` endpoints, with the echo in
the hello because a WebSocket upgrade cannot carry a header a script sets. No IP rule. A caller that says nothing of
its origin — curl, even with a stolen cookie — is not a page. A refused socket is closed as a policy violation
(`proof`); a refused stream or POST is answered 404 (403 for another origin, as the live stream is).

**Calls.** Up: `{"type":"call","id","op","args","key"}`, `{"type":"query","id","op","args"}`, `{"type":"cancel","id"}`.
Down: `{"type":"reply","id", "ok":… | "refused":{"kind","sentence"} | "fault":{"reference"} | "unknown":true}`. Each
registered op is a **read** or a **write** (`DataCallKind`):

- writes run one after another in the order the page sent them ("save, then delete");
- a read waits for the writes the page sent **before** it — "save, then reload the list" shows what was saved — and
  otherwise runs at once, beside every other read: a slow read holds up nothing, and a write sent after a read does not
  hold that read up; a `query` may name only a read;
- every write carries a `key` (the client draws one per call); a write without one is malformed: it never runs and is
  answered at once with `refused` (kind `malformed`), so the page never waits out its timeout;
- a write answers once per `key`: an in-memory LRU (`DataReplayCache`, 4096 answers, ten minutes; owner Q11) keyed by
  user and key holds the answer — or the write still running — so the same key sent again answers the same and does
  not run again, on this channel or a later one of the same user. A server restart in between may run it twice;
  accepted;
- the caps are a live session's: more calls running than `MaxPendingHandlers` (or their bytes past
  `MaxPendingHandlerBytes`) ends the connection (`handler backlog`) and the page reconnects; `HandlerTimeout` cancels
  a call that runs past it and answers a fault; `MaxInboundFramesPerSecond` counts a socket's frames and a POST's
  batch alike (`frame rate`); `SendTimeout` aborts a connection whose page stopped reading;
- an op the server does not have — or a write sent as a query — is answered `unknown`; an exception is a `fault` with
  the reference the log line carries, a refusal the app's code threw is `refused` with its sentence;
- `cancel` trips the call's token and it is answered with nothing; a write cancelled before its turn never runs, and
  its key is free again.

**Resend.** The client holds every call until it is answered or cancelled (`DataPending`, beside the client; the live
events' own resend is `createUnacked` in `rask-resend.ts`) and sends everything held, in order, each time the server says `ready`. A call the
server still runs is not started twice; its answer goes to whichever connection is attached when it is known — and
again to the resend, since the first may have gone to the dead connection. The client takes an answer once.

**Parts.** A reply larger than the page's `limit` (its half, between 64 and 32 768 characters; 32 768 with no limit)
goes as `{"type":"part","id","seq","of","data"}` frames: the `data` of every piece joined in `seq` order is the reply
frame's text. Pieces of different replies may interleave, so a large answer does not hold up small ones; a piece never
ends inside a surrogate pair. A drop discards the pieces so far: the call is sent again and answered whole.

**Contract.** The contract is a hash over every registered op and its kind (`DataCalls.Contract`). A hello with
another contract — a page built before or after a deploy — is answered `{"type":"rebuild","contract":…}` and the
connection ends; nothing it sends runs. The client hands that to its `rebuild` callback (load the new build).

Not yet here (later steps): switching a render session's socket to data mode in place (`auto`), server-held queries
and their `data` pushes, `event`, `drop`, hibernation of a data channel, and authorization per call (the frozen site's
component).

## On this page

- [The render walk & diff codec](live-rendering-codec.md) — the parallel HTML+frame walk, the edit-op codec, keyed reconciliation.
- [Cache, head & dispatch](live-rendering-runtime.md) — SessionRenderCache, head/query-nav, handler ordering, slow-connection.

## See also

- [`../diagnostics.md`](https://rask.sh/docs/guides/diagnostics/) — **RASK022** (warning) flags a keyless list
  item that would reconcile positionally; add a `.Key(…)` to get trusted keyed structural
  ops instead of a full-HTML morph.
- [Framework map](framework-map.md#the-load-bearing-invariants) — the load-bearing invariants (the authoritative summary).
- [`../authentication.md`](https://rask.sh/docs/guides/authentication/) — the auth handshake that forces full
  HTML (the `auth` out-of-band instruction the diff path gates out).
