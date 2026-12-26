using System.Buffers;
using System.Text;
using System.Text.Json;
using Rask.Core.Live;

namespace Rask.Wasm.DataMode;

/// <summary>
///     The data channel's client: a browser-rendered page's calls to the server over its live connection in data mode,
///     and their answers. The server's end is <c>Rask.Server.DataMode.DataChannel</c>.
/// </summary>
/// <remarks>
///     <para>
///         Transport-blind. The connection — the WebSocket, or the SSE stream plus POSTs — is handed in as a send once it
///         is open (<see cref="Opened" />) and taken away when it ends (<see cref="Closed" />); what comes down it is
///         handed to <see cref="Receive" />. The browser keeps only "send this text" and "this text came"; every rule of
///         the protocol is here, in C#, beside the server that speaks the other half.
///     </para>
///     <para>
///         The wire (<c>docs/architecture/live-rendering.md</c>, "Data mode"): up <c>{"type":"call","id","op","args","key"}</c>,
///         <c>{"type":"query","id","op","args"}</c>, <c>{"type":"cancel","id"}</c>; down <c>{"type":"ready","session",
///         "contract"}</c>, <c>{"type":"reply","id",ok|refused|fault|unknown}</c>, <c>{"type":"part","id","seq","of",
///         "data"}</c>, <c>{"type":"rebuild","contract"}</c>.
///     </para>
///     <para>
///         A call is held (<see cref="DataPending" />) from the moment it is made until it is answered or cancelled, and
///         everything held goes again, in order, each time the server says <c>ready</c> — the first time and after every
///         drop. A write carries a key drawn once, so the server answers a write it already ran from memory instead of
///         running it again.
///     </para>
/// </remarks>
/// <param name="options">The contract, the proof, the rebuild callback, and the key and limit choices.</param>
internal sealed class DataChannelClient(DataChannelOptions options)
{
    private readonly Dictionary<long, TaskCompletionSource<DataAnswer>> _answers = [];
    private readonly Lock _gate = new();
    private readonly Dictionary<long, Parts> _parts = [];
    private readonly DataPending _pending = new();
    private long _lastId;
    private bool _ready;
    private Action<string>? _send;

    /// <summary>The channel the server named, which the next hello asks to come back to.</summary>
    public string? Session { get; private set; }

    /// <summary>How many calls wait for an answer.</summary>
    public int Waiting
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count;
            }
        }
    }

    /// <summary>The socket's hello: <c>mode:"data"</c>, the proof, the contract, and the channel to come back to.</summary>
    /// <returns>The hello frame's text.</returns>
    public string Hello() =>
        Frame(writer =>
        {
            writer.WriteString("type"u8, "hello"u8);
            writer.WriteString("mode"u8, DataModeWire.Mode);
            writer.WriteString("proof"u8, options.Proof() ?? "");
            writer.WriteString("contract"u8, options.Contract);
            if (Session is { } session)
            {
                writer.WriteString("session"u8, session);
            }

            if (options.Limit is { } limit)
            {
                writer.WriteNumber("limit"u8, limit);
            }
        });

    /// <summary>The same as <see cref="Hello" />, as the headers an SSE stream's GET carries.</summary>
    /// <returns>The headers, by name.</returns>
    public IReadOnlyDictionary<string, string> HelloHeaders()
    {
        var headers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [DataModeWire.ModeHeader] = DataModeWire.Mode,
            [DataModeWire.ProofHeader] = options.Proof() ?? "",
            [DataModeWire.ContractHeader] = options.Contract,
        };
        if (Session is { } session)
        {
            headers[DataModeWire.SessionHeader] = session;
        }

        if (options.Limit is { } limit)
        {
            headers[DataModeWire.LimitHeader] = limit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return headers;
    }

    /// <summary>A connection opened: what is held goes on it once the server says <c>ready</c>.</summary>
    /// <param name="send">Sends one frame's text on the connection.</param>
    public void Opened(Action<string> send)
    {
        lock (_gate)
        {
            _send = send;
            _ready = false;
        }
    }

    /// <summary>The connection ended: nothing is sent until the next one is ready, and a reply cut short comes whole again.</summary>
    public void Closed()
    {
        lock (_gate)
        {
            _send = null;
            _ready = false;
            _parts.Clear();
        }
    }

    /// <summary>A call that may write: runs after the writes made before it, once per key.</summary>
    /// <param name="op">The registered op.</param>
    /// <param name="args">Its arguments as one JSON value, or null for none.</param>
    /// <returns>The call in flight.</returns>
    public DataCallInFlight Call(string op, string? args) => Start(write: true, op, args);

    /// <summary>A read: runs at once, beside everything.</summary>
    /// <param name="op">The registered op.</param>
    /// <param name="args">Its arguments as one JSON value, or null for none.</param>
    /// <returns>The call in flight.</returns>
    public DataCallInFlight Query(string op, string? args) => Start(write: false, op, args);

    /// <summary>A frame the server sent. A frame that is not one of the channel's is passed over.</summary>
    /// <param name="message">The frame's text.</param>
    public void Receive(string message)
    {
        string? rebuild;
        lock (_gate)
        {
            rebuild = Take(message);
        }

        if (rebuild is not null)
        {
            options.Rebuild(rebuild);
        }
    }

    private DataCallInFlight Start(bool write, string op, string? args)
    {
        lock (_gate)
        {
            var id = ++_lastId;
            var key = write ? options.NewKey() : null;
            var frame = Frame(writer =>
            {
                writer.WriteString("type"u8, write ? "call"u8 : "query"u8);
                writer.WriteNumber("id"u8, id);
                writer.WriteString("op"u8, op);
                writer.WritePropertyName("args"u8);
                writer.WriteRawValue(args ?? "null");
                if (key is not null)
                {
                    writer.WriteString("key"u8, key);
                }
            });

            var answer = new TaskCompletionSource<DataAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
            _answers[id] = answer;
            _pending.Add(id, frame);
            if (_ready)
            {
                _send?.Invoke(frame);
            }

            return new DataCallInFlight(id, answer.Task, Cancel);
        }
    }

    private void Cancel(long id)
    {
        lock (_gate)
        {
            if (!_pending.Settle(id))
            {
                return;
            }

            _parts.Remove(id);
            if (_ready)
            {
                _send?.Invoke(Frame(writer =>
                {
                    writer.WriteString("type"u8, "cancel"u8);
                    writer.WriteNumber("id"u8, id);
                }));
            }

            Answer(id, DataAnswer.Cancelled);
        }
    }

    // Takes one frame in; answers the contract to rebuild for, when the server named another.
    private string? Take(string message)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(message);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            var frame = document.RootElement;
            if (frame.ValueKind != JsonValueKind.Object || Text(frame, "type") is not { } type)
            {
                return null;
            }

            switch (type)
            {
                case "ready":
                    Session = Text(frame, "session") ?? Session;
                    _ready = true;
                    if (_send is { } send)
                    {
                        foreach (var held in _pending.Again())
                        {
                            send(held);
                        }
                    }

                    return null;
                case "reply":
                    Replied(frame);
                    return null;
                case "part":
                    return Piece(frame);
                case "rebuild":
                    _ready = false;
                    return Text(frame, "contract") ?? "";
                default:
                    return null;
            }
        }
    }

    private void Replied(JsonElement frame)
    {
        // A reply for a call no longer held — cancelled, or answered on the connection before — is said once only.
        if (Id(frame) is not { } id || !_pending.Settle(id))
        {
            return;
        }

        _parts.Remove(id);
        Answer(id, Of(frame));
    }

    private static DataAnswer Of(JsonElement frame)
    {
        if (frame.TryGetProperty("ok"u8, out var ok))
        {
            return new DataAnswer.Ok(ok.Clone());
        }

        if (frame.TryGetProperty("refused"u8, out var refused) && refused.ValueKind == JsonValueKind.Object)
        {
            return new DataAnswer.Refused(Text(refused, "kind") ?? "", Text(refused, "sentence") ?? "");
        }

        if (frame.TryGetProperty("fault"u8, out var fault) && fault.ValueKind == JsonValueKind.Object)
        {
            return new DataAnswer.Fault(Text(fault, "reference") ?? "");
        }

        return DataAnswer.NotKnown;
    }

    private string? Piece(JsonElement frame)
    {
        if (Id(frame) is not { } id
            || Int(frame, "seq") is not { } seq
            || Int(frame, "of") is not { } of
            || Text(frame, "data") is not { } data
            || !_pending.Holds(id)
            || seq < 0
            || seq >= of)
        {
            return null;
        }

        if (!_parts.TryGetValue(id, out var held) || held.Pieces.Length != of)
        {
            held = new Parts(new string?[of]);
            _parts[id] = held;
        }

        if (held.Pieces[seq] is null)
        {
            held.Pieces[seq] = data;
            held.Count++;
        }

        if (held.Count < of)
        {
            return null;
        }

        _parts.Remove(id);
        return Take(string.Concat(held.Pieces));
    }

    private void Answer(long id, DataAnswer answer)
    {
        if (_answers.Remove(id, out var waiting))
        {
            waiting.TrySetResult(answer);
        }
    }

    private static long? Id(JsonElement frame) =>
        frame.TryGetProperty("id"u8, out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var n) ? n : null;

    private static int? Int(JsonElement frame, string name) =>
        frame.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) ? n : null;

    private static string? Text(JsonElement frame, string name) =>
        frame.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Frame(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>(128);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    // The pieces of one reply so far, by seq.
    private sealed class Parts(string?[] pieces)
    {
        public string?[] Pieces { get; } = pieces;

        public int Count { get; set; }
    }
}
