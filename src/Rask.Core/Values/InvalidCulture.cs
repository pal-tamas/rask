using Rask.Core.Globalization;

namespace Rask.Values;

/// <summary>
///     A tag Unicode CLDR has no culture of — <c>Culture.Of("xx")</c> — refused as an unprocessable value (422).
/// </summary>
#pragma warning disable CA1710 // named for what it says, as Rask's refusals are (contributing/api-style.md)
#pragma warning disable RCS1194 // a refusal is built from its sentence, never from a bare message
public sealed class InvalidCulture : UnprocessableContent
#pragma warning restore RCS1194
#pragma warning restore CA1710
{
    internal InvalidCulture(string? tag) => Tag = tag;

    /// <summary>The tag as it was given.</summary>
    public string? Tag { get; }

    /// <inheritdoc />
    public override string Sentence =>
        RaskStrings.Get(RaskString.CultureUnknown, "\"{0}\" is no culture Unicode CLDR has data for.", Tag);
}
