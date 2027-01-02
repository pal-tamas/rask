using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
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
    private readonly JsonSerializerOptions? _options;

    /// <summary>Carries <paramref name="refusal" />, its sentence the message.</summary>
    /// <param name="refusal">What the value object's rules said.</param>
    /// <param name="options">The options the body was read with: their metadata names the C# member a JSON name stands for.</param>
    internal RefusedJsonValueException(UnprocessableContent refusal, JsonSerializerOptions? options = null)
        : base(refusal.Message, refusal)
    {
        _refusal = refusal;
        _options = options;
        if (Watched.Value is { Value: null } watching)
        {
            watching.Value = this;
        }
    }

    /// <summary>The value refused as JSON was read in the flow being watched, or null.</summary>
    internal static RefusedJsonValueException? Seen => Watched.Value?.Value;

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

    /// <summary>The refusal's failures, each under the member the reader was on, named from the path alone.</summary>
    public IReadOnlyList<FieldFailure> Failures => FailuresIn(null);

    /// <summary>
    ///     The refusal's failures, each under the C# member the reader was on — <c>Lines[1].Quantity</c>, and
    ///     <c>ReturnSeats</c> for a member the client knows as <c>return_seats</c> — so a field has one key whether its
    ///     value object or the model's own <c>Problem.At(ReturnSeats)</c> refused it.
    /// </summary>
    /// <param name="body">The type the body was read as, or null when it is not known.</param>
    internal IReadOnlyList<FieldFailure> FailuresIn(Type? body)
    {
        var at = Member(Path, body, _options);
        return [.. _refusal.Failures.Select(failure => failure with { Fields = Under(at, failure.Fields) })];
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
    ///     The C# member a JSON path names, walked through the serializer's own metadata from <paramref name="body" />:
    ///     <c>$.lines[1].quantity</c> is <c>Lines[1].Quantity</c>, <c>$.return_seats</c> is the member
    ///     <c>[JsonPropertyName("return_seats")]</c> is on, and the body itself (<c>$</c>) is no member. Where there is no
    ///     metadata — no body type, a dictionary's key, a name nothing declares — the segment is the JSON name with its
    ///     first letter upper-cased.
    /// </summary>
    internal static string Member(string? path, Type? body = null, JsonSerializerOptions? options = null)
    {
        if (string.IsNullOrEmpty(path) || string.Equals(path, "$", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        var member = new StringBuilder(path.Length);
        var at = path[0] == '$' ? 1 : 0;
        var current = options is null ? null : body;
        while (at < path.Length)
        {
            if (path[at] == '.')
            {
                var next = path.IndexOfAny(['.', '['], at + 1);
                var end = next < 0 ? path.Length : next;
                current = Name(path[(at + 1)..end], current, options, member);
                at = end;
            }
            else if (path.AsSpan(at).StartsWith("['", StringComparison.Ordinal) && path.IndexOf("']", at, StringComparison.Ordinal) is var quoted and > 0)
            {
                current = Name(path[(at + 2)..quoted], current, options, member);
                at = quoted + 2;
            }
            else
            {
                var close = path.IndexOf(']', at);
                var stop = close < 0 ? path.Length : close + 1;
                member.Append(path, at, stop - at);
                current = ElementOf(current, options);
                at = stop;
            }
        }

        return member.ToString();
    }

    // One member: the C# name the serializer's metadata gives the JSON name, else the JSON name capitalised. Hands back the
    // member's type, to walk on from, or null once there is no metadata to walk.
    private static Type? Name(string json, Type? owner, JsonSerializerOptions? options, StringBuilder member)
    {
        if (json.Length == 0)
        {
            return null;
        }

        if (member.Length > 0)
        {
            member.Append('.');
        }

        if (InfoOf(owner, options) is { Kind: JsonTypeInfoKind.Object } info
            && (info.Properties.FirstOrDefault(candidate => string.Equals(candidate.Name, json, StringComparison.Ordinal))
                ?? info.Properties.FirstOrDefault(candidate => string.Equals(candidate.Name, json, StringComparison.OrdinalIgnoreCase)))
                is { } property)
        {
            member.Append(property.AttributeProvider is MemberInfo declared ? declared.Name : Capitalised(json));
            return property.PropertyType;
        }

        member.Append(Capitalised(json));
        return null;
    }

    private static string Capitalised(string json) => string.Create(json.Length, json, static (span, name) =>
    {
        name.AsSpan().CopyTo(span);
        span[0] = char.ToUpperInvariant(span[0]);
    });

    // An index walks into the collection's items.
    private static Type? ElementOf(Type? collection, JsonSerializerOptions? options) =>
        InfoOf(collection, options) is { Kind: JsonTypeInfoKind.Enumerable, ElementType: { } item } ? item : null;

    // The serializer's own metadata for a type, or null where there is none to ask (a source-generated context that does
    // not know it): a name is then only capitalised, never guessed further.
    private static JsonTypeInfo? InfoOf(Type? type, JsonSerializerOptions? options)
    {
        if (type is null || options is null)
        {
            return null;
        }

        try
        {
            return options.GetTypeInfo(Nullable.GetUnderlyingType(type) ?? type);
        }
        catch (NotSupportedException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
