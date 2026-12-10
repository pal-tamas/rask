using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Rask.Wire;

namespace Rask.Values;

// A value object its rules refused as System.Text.Json read it (ValueJsonConverter). Thrown as a JsonException, because
// that is the one exception a JSON reader's caller handles as "the body was wrong" — ASP.NET's minimal API and MVC's
// input formatter both do, and System.Text.Json writes the path it was reading (`$.lines[1].quantity`) onto it. It
// carries the refusal, and names its fields from that path, so whatever answers it — the endpoint filter, the action
// filter, the problem writer — says each sentence under the member it is about, as every other refusal does.
#pragma warning disable S3871 // Rask's own: Rask's endpoint seams read it through IFieldFailures, and no app code is meant to catch it.
#pragma warning disable RCS1194 // built from the refusal it carries, never from a bare message
internal sealed class RefusedJsonValueException : JsonException, IFieldFailures
#pragma warning restore RCS1194
#pragma warning restore S3871
{
    // Where an endpoint watches for one (Watch): its binding answers a body it cannot read with a bare 400 and keeps the
    // exception to its log, so the refusal is noted here as it is made, for the endpoint to answer it after.
    private static readonly AsyncLocal<StrongBox<RefusedJsonValueException?>?> Watched = new();

    private readonly UnprocessableContent _refusal;

    /// <summary>Carries <paramref name="refusal" />, its sentence the message.</summary>
    internal RefusedJsonValueException(UnprocessableContent refusal)
        : base(refusal.Message, refusal)
    {
        _refusal = refusal;
        if (Watched.Value is { Value: null } watching)
        {
            watching.Value = this;
        }
    }

    /// <summary>
    ///     Watches the work that follows in this flow for a value refused as JSON is read: the first one lands in the box.
    ///     Called at the top of an async method, so the watch ends with it.
    /// </summary>
    internal static StrongBox<RefusedJsonValueException?> Watch()
    {
        var box = new StrongBox<RefusedJsonValueException?>();
        Watched.Value = box;
        return box;
    }

    /// <summary>The refusal's failures, each under the member the reader was on: <c>Lines[1].Quantity</c>.</summary>
    public IReadOnlyList<FieldFailure> Failures
    {
        get
        {
            var at = Member(Path);
            return [.. _refusal.Failures.Select(failure => failure with { Fields = Under(at, failure.Fields) })];
        }
    }

    // A one-value value object's own problem names no member, so it is the field's; one that names a member is under it.
    private static string[] Under(string at, IReadOnlyList<string> fields)
    {
        if (fields.Count == 0)
        {
            return at.Length == 0 ? [] : [at];
        }

        return [.. fields.Select(field => at.Length == 0 ? field : at + "." + field)];
    }

    /// <summary>
    ///     The member a JSON path names, as C# names it under System.Text.Json's web defaults: <c>$.lines[1].quantity</c> is
    ///     <c>Lines[1].Quantity</c>, <c>$['unit price']</c> is <c>Unit price</c>, and the body itself (<c>$</c>) is no member.
    /// </summary>
    internal static string Member(string? path)
    {
        if (string.IsNullOrEmpty(path) || string.Equals(path, "$", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        var member = new StringBuilder(path.Length);
        var at = path[0] == '$' ? 1 : 0;
        while (at < path.Length)
        {
            if (path[at] == '.')
            {
                var next = path.IndexOfAny(['.', '['], at + 1);
                var end = next < 0 ? path.Length : next;
                Name(path, at + 1, end, member);
                at = end;
            }
            else if (path.AsSpan(at).StartsWith("['", StringComparison.Ordinal) && path.IndexOf("']", at, StringComparison.Ordinal) is var quoted and > 0)
            {
                Name(path, at + 2, quoted, member);
                at = quoted + 2;
            }
            else
            {
                var close = path.IndexOf(']', at);
                var stop = close < 0 ? path.Length : close + 1;
                member.Append(path, at, stop - at);
                at = stop;
            }
        }

        return member.ToString();
    }

    // One member's name, its first letter upper-cased as C# writes it.
    private static void Name(string path, int start, int end, StringBuilder member)
    {
        if (end <= start)
        {
            return;
        }

        if (member.Length > 0)
        {
            member.Append('.');
        }

        member.Append(char.ToUpperInvariant(path[start])).Append(path, start + 1, end - start - 1);
    }
}
