using System.Globalization;
using System.Text.Json;

namespace Rask.Core.Forms;

/// <summary>
///     What the browser last sent for each bound field of one session: written beside the field as
///     <c>data-rask-heard="&lt;count&gt;:&lt;text&gt;"</c> so the browser can tell the page's answer from a render that
///     knows nothing newer (#1245).
/// </summary>
/// <remarks>
///     <para>
///         A bound field that waits for the next action keeps what the reader typed while it has focus, against
///         every render — a reply to something else knows nothing about it (rask-morph.ts). The render that answers
///         the action the field went with is different: the page heard the field, and what it renders is the
///         model's value now. A chat box its submit empties is rendered empty — and since the last render had it
///         empty too, the diff says nothing, and the box kept the message. With what it heard beside it, the browser
///         knows: a field that still holds exactly that takes the rendered value, focused or not.
///     </para>
///     <para>
///         The count moves with every <c>change</c> heard, so the same message sent twice is a new word each time,
///         and the browser acts on a word once. Nothing takes it back out: removing it would be a frame of its own.
///         At most <see cref="Most" /> fields are kept.
///     </para>
///     <para>
///         A field is known by its handler, what it writes and where, and never by the handler's id: a message that appears under one field takes an id, and every
///         id behind it is the next field's then. By its id, a password went beside the field before it.
///     </para>
///     <para>
///         A secret field gets the count alone (<c>data-rask-heard="3"</c>), and the browser then only ever CLEARS it,
///         when the page renders it empty. Its text is never kept here, so no slip can write it into a page, a frame or an answer.
///     </para>
/// </remarks>
internal sealed class HeardValues
{
    private const int Most = 64;

    private readonly Lock _gate = new();
    private readonly List<Word> _heard = [];

    /// <summary>An event is dispatched: the value a <c>change</c> carries is kept for its field; of a secret, that one came, and of any other control nothing.</summary>
    /// <param name="handler">The handler the event reached.</param>
    /// <param name="payload">The event.</param>
    public void Hear(Delegate handler, JsonElement payload)
    {
        var isSecret = handler.Target is SecretWrite;
        if (!isSecret && !BoundFieldHandlers.IsPlainWrite(handler))
        {
            return;
        }

        if (payload.ValueKind != JsonValueKind.Object
            || !payload.TryGetProperty("type", out var type) || !type.ValueEquals("change"u8)
            || !payload.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.String)
        {
            return;
        }

        lock (_gate)
        {
            var at = IndexOf(handler);
            if (at < 0 && _heard.Count >= Most)
            {
                _heard.Clear();
            }

            var word = new Word(handler, at < 0 ? 1 : _heard[at].Count + 1, isSecret ? null : value.GetString());
            if (at < 0)
            {
                _heard.Add(word);
            }
            else
            {
                _heard[at] = word;
            }
        }
    }

    /// <summary>What the browser last sent for the field <paramref name="handler" /> commits, or null.</summary>
    /// <param name="handler">The field's handler, as this render registered it.</param>
    public string? Told(Delegate handler)
    {
        lock (_gate)
        {
            if (IndexOf(handler) is not (>= 0 and var at))
            {
                return null;
            }

            var (_, count, text) = _heard[at];
            return text is null
                ? count.ToString(CultureInfo.InvariantCulture)
                : string.Create(CultureInfo.InvariantCulture, $"{count}:{text}");
        }
    }

    private int IndexOf(Delegate handler) => _heard.Count == 0 ? -1 : _heard.FindIndex(word => HandlerSameness.Same(word.Handler, handler));

    private readonly record struct Word(Delegate Handler, int Count, string? Text);
}
