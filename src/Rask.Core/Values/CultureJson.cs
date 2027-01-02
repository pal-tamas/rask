namespace Rask.Values;

/// <summary>Writes and reads a <see cref="Culture" /> as its BCP&#160;47 tag, for System.Text.Json.</summary>
internal sealed class CultureJson : IsoCodeJson<Culture>
{
    /// <inheritdoc />
    protected override bool TryOf(string? code, out Culture? value) => Culture.TryOf(code, out value);

    /// <inheritdoc />
    protected override string CodeOf(Culture value) => value.Tag;

    /// <inheritdoc />
    protected override UnprocessableContent Refusal(string? code) => new InvalidCulture(code);
}
