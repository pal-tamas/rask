namespace Rask.Values;

/// <summary>
///     What a <see cref="FileValue" /> was handed — once <c>Rask:Uploads:&lt;Name&gt;</c> has said its word
///     (<see cref="UploadLimits" />) — and what they say of a file: before it is read, from its name and size alone, and
///     once its bytes are in hand.
/// </summary>
/// <param name="MaxSize">The most bytes it may hold; 0 for no limit of its own.</param>
/// <param name="Types">The extensions it may have, each with its dot and in small letters (<c>.pdf</c>); empty for any.</param>
/// <param name="Message">The value object's own words for every rule but a missing file, or null for the framework's.</param>
internal sealed record FileRules(long MaxSize, IReadOnlyList<string> Types, string? Message) : IValueRules
{
    /// <summary>The rules as declared: <c>"PDF"</c>, <c>"pdf"</c> and <c>".pdf"</c> are all <c>.pdf</c>.</summary>
    internal static FileRules Declared(long maxSize, IReadOnlyList<string>? types, string? message)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxSize);
        return new FileRules(maxSize, Extensions(types), message);
    }

    /// <summary>What the input's <c>accept</c> is told: <c>.pdf,.jpg</c>; null for any file.</summary>
    internal string? Accept => Types.Count == 0 ? null : string.Join(",", Types);

    /// <summary>
    ///     What a file of this name and size is told before a byte of it is read — empty, too large, of a type it does
    ///     not take — or null when it may be read: what a picker says before it uploads anything.
    /// </summary>
    internal string? Refusal(string name, long size) =>
        Known(name, size, ReadOnlySpan<byte>.Empty, read: false) is [var first, ..] ? first.Message : null;

    /// <summary>Everything these rules say against <paramref name="file" />: its size, its extension, then its bytes.</summary>
    internal List<Problem>? Problems(Upload? file)
    {
        if (file is null)
        {
            return [Say(ValueProblemKind.Required, null, message: null)];
        }

        return ValueWords.Once(Known(file.Name, file.Size, file.Content, read: true), Message);
    }

    /// <summary>Normalises extensions as an input's <c>accept</c> and a file name write them.</summary>
    internal static IReadOnlyList<string> Extensions(IEnumerable<string>? types) =>
        types is null
            ? []
            : [.. types.Where(static t => !string.IsNullOrWhiteSpace(t))
                .Select(static t => t.Trim().ToLowerInvariant())
                .Select(static t => t.StartsWith('.') ? t : "." + t)
                .Distinct(StringComparer.Ordinal)];

    private List<Problem>? Known(string name, long size, ReadOnlySpan<byte> content, bool read)
    {
        List<Problem>? problems = null;
        if (size == 0)
        {
            (problems ??= []).Add(Say(ValueProblemKind.FileEmpty, null, Message));
            return problems;
        }

        if (MaxSize > 0 && size > MaxSize)
        {
            (problems ??= []).Add(Say(ValueProblemKind.FileTooLarge, FileSize.Format(MaxSize), Message));
        }

        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (Types.Count > 0 && !Types.Contains(extension, StringComparer.Ordinal))
        {
            (problems ??= []).Add(Say(ValueProblemKind.FileType, string.Join(", ", Types), Message));
        }
        else if (read && !FileSignatures.Matches(extension, content))
        {
            (problems ??= []).Add(Say(ValueProblemKind.FileContent, extension, Message));
        }

        return problems;
    }

    private static Problem Say(ValueProblemKind kind, object? limit, string? message) =>
        Problem.Whole(ValueWords.Say(new ValueProblem(kind, limit, message)));
}
