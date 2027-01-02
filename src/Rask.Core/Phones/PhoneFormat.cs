namespace Rask.Core.Phones;

/// <summary>
///     One way a region writes its numbers: the national numbers it fits, the leading digits that pick it, and what it
///     writes them as at home (the national prefix in it: <c>(06 1) 234 5678</c>) and from abroad (<c>1 234 5678</c>).
/// </summary>
internal sealed class PhoneFormat
{
    private readonly string _national;
    private readonly string? _international;

    /// <summary>A format from its metadata fields.</summary>
    /// <param name="pattern">The national numbers it fits, its groups the parts it writes.</param>
    /// <param name="leadingDigits">The digits such a number begins with; empty for any.</param>
    /// <param name="national">What it writes at home, <c>$1</c> for the first group.</param>
    /// <param name="international">What it writes from abroad; empty for a number never written from abroad.</param>
    public PhoneFormat(string pattern, string leadingDigits, string national, string international)
    {
        Pattern = new PhonePattern(pattern);
        LeadingDigits = PhonePattern.Of(leadingDigits);
        _national = PhoneTemplate.Braced(national);
        _international = international.Length == 0 ? null : PhoneTemplate.Braced(international);
    }

    /// <summary>The national numbers it fits.</summary>
    public PhonePattern Pattern { get; }

    /// <summary>The digits such a number begins with, or null for any.</summary>
    public PhonePattern? LeadingDigits { get; }

    /// <summary>
    ///     <paramref name="nationalNumber" /> written this way, or null when the format does not fit it (or, from abroad,
    ///     writes no such number).
    /// </summary>
    public string? Write(string nationalNumber, bool international)
    {
        var replacement = international ? _international : _national;
        if (replacement is null || LeadingDigits?.Begins(nationalNumber) == false || !Pattern.Matches(nationalNumber))
        {
            return null;
        }

        return Pattern.Whole.Replace(nationalNumber, replacement);
    }
}
