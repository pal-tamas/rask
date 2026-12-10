using System.ComponentModel.DataAnnotations;

namespace Rask.Values;

// The format each kind of text is held to: an email address and a phone number exactly as [EmailAddress] and [Phone]
// check them (the attributes themselves ask, so the two paths never drift apart), a web address as an absolute http or
// https URI.
internal static class TextFormats
{
    private static readonly EmailAddressAttribute EmailRule = new();
    private static readonly PhoneAttribute PhoneRule = new();

    /// <summary>
    ///     The rule a filled <paramref name="text" /> of the declared kind breaks, with the limit its words name (a tax
    ///     number's example), or null when its format is kept.
    /// </summary>
    public static (ValueProblemKind Kind, object? Limit)? Refusal(TextDeclared declared, string text) =>
        declared.Kind switch
        {
            TextKind.Email when !EmailRule.IsValid(text) => (ValueProblemKind.Email, null),
            TextKind.Phone when !PhoneRule.IsValid(text) => (ValueProblemKind.Phone, null),
            TextKind.Url when !IsWebAddress(text) => (ValueProblemKind.Url, null),
            TextKind.TaxNumber when TaxNumberForms.Stored(text, declared.Region!) is null =>
                (ValueProblemKind.TaxNumber, TaxNumberForms.Example(declared.Region!)),
            TextKind.Iban when IbanForms.Stored(text, declared.Region!) is null =>
                (ValueProblemKind.Iban, IbanForms.Example(declared.Region!)),
            _ => null,
        };

    /// <summary>
    ///     The text as its kind keeps it: a tax number compacted, with its country (<c>HU12345676241</c>); an IBAN in its
    ///     electronic form (<c>HU42117730161111101800000000</c>); any other as it is.
    /// </summary>
    public static string Kept(TextDeclared declared, string text) =>
        declared.Kind switch
        {
            TextKind.TaxNumber when TaxNumberForms.Stored(text, declared.Region!) is { } stored => stored,
            TextKind.Iban when IbanForms.Stored(text, declared.Region!) is { } stored => stored,
            _ => text,
        };

    private static bool IsWebAddress(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var address) &&
        (string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) ||
         string.Equals(address.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)) &&
        address.Host.Length > 0;
}
