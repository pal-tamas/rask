using System.Globalization;
using System.Text.Json;
using Rask.Core.Live;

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
///         The word is for the input on the screen, and not for the object it writes: "if you still hold what I heard, take the new value". With rows keyed by their
///         place, the input of a row that was removed goes on for the next one. It still holds the first row's text, and lets go of it only when the word says that
///         text. Kept by the row's object, or forgotten, the word would leave one row's text standing over another row's value. Kept by the handler's id, it went
///         to the field before it once a message had appeared. So it is kept by where the input stands (<see cref="FieldPlace" />).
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

    /// <summary>An event is dispatched: the value a <c>change</c> carries is kept for its field; of a secret, that one came, and of a control that is not bound, nothing.</summary>
    /// <param name="page">The root of the page, which knows where its fields stand.</param>
    /// <param name="handlerId">The handler the event is for.</param>
    /// <param name="handler">The handler it reached.</param>
    /// <param name="payload">The event.</param>
    public void Hear(Component page, string handlerId, Delegate handler, JsonElement payload)
    {
        if (!BoundFieldHandlers.IsFieldWrite(handler) || payload.ValueKind != JsonValueKind.Object
            || !payload.TryGetProperty("type", out var type) || !type.ValueEquals("change"u8)
            || !payload.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.String
            || page.FieldPlaceOf(handlerId, handler) is not { } field)
        {
            return;
        }

        lock (_gate)
        {
            var at = IndexOf(field);
            if (at < 0 && _heard.Count >= Most)
            {
                _heard.Clear();
            }

            var word = new Word(field, at < 0 ? 1 : _heard[at].Count + 1, handler.Target is SecretWrite ? null : value.GetString());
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

    /// <summary>What the browser last sent for the field that commits through <paramref name="handlerId" />, or null.</summary>
    /// <param name="page">The root of the page.</param>
    /// <param name="handlerId">The field's handler, as this render registered it.</param>
    /// <param name="secret">The field holds a secret: only the count is written, never the text.</param>
    public string? Told(Component page, string handlerId, bool secret = false)
    {
        lock (_gate)
        {
            // Nothing was ever sent, as on every first page: no field is asked where it stands.
            if (_heard.Count == 0 || page.FieldPlaceOf(handlerId) is not { } field || IndexOf(field) is not (>= 0 and var at))
            {
                return null;
            }

            var (_, count, text) = _heard[at];
            if (text is null != secret)
            {
                return null;
            }

            return secret
                ? count.ToString(CultureInfo.InvariantCulture)
                : string.Create(CultureInfo.InvariantCulture, $"{count}:{text}");
        }
    }

    private int IndexOf(FieldPlace field) => _heard.FindIndex(word => word.Field.Is(field));

    private readonly record struct Word(FieldPlace Field, int Count, string? Text);
}
