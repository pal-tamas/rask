using Rask.Core.Phones;
using Oracle = PhoneNumbers;

namespace Rask.Core.Tests.Phones;

/// <summary>
///     Rask's phone engine against libphonenumber-csharp, the C# port of Google's own, over a corpus built from the
///     metadata's example numbers: each as typed at home, with its national prefix, after its calling code, as the oracle
///     writes it, a digit short, a digit long, and with a digit changed. Both must agree on whether it is a number and, when
///     it is, on its E.164, region, kind and both written forms.
/// </summary>
/// <remarks>
///     A periodic check, not a gate: it runs only with <c>RASK_PHONE_ORACLE=1</c>. Google's release reaches the metadata
///     follower (scripts/upstream/phonenumbers.py) and the NuGet package on different days, and a day the two disagree is
///     no fault of either. Where Rask is stricter on purpose — a national prefix after a calling code (<c>+36 06 30…</c>),
///     letters, extensions — the corpus has no such input.
/// </remarks>
public sealed class PhoneOracleTests
{
    private static readonly Oracle.PhoneNumberUtil Util = Oracle.PhoneNumberUtil.GetInstance();

    [Fact]
    public void The_engine_agrees_with_libphonenumber_on_every_number_of_the_corpus()
    {
        Assert.SkipUnless(string.Equals(Environment.GetEnvironmentVariable("RASK_PHONE_ORACLE"), "1", StringComparison.Ordinal), "RASK_PHONE_ORACLE=1 runs the libphonenumber oracle");
        var corpus = Corpus().ToList();

        var disagreements = corpus.Select(Disagreement).OfType<string>().ToList();

        Assert.True(corpus.Count > 10_000, $"only {corpus.Count} numbers in the corpus");
        Assert.True(disagreements.Count == 0, $"{disagreements.Count} of {corpus.Count}:\n{string.Join('\n', disagreements.Take(50))}");
    }

    private static IEnumerable<(string Text, string Home)> Corpus()
    {
        foreach (var example in PhoneExample.All())
        {
            var digits = example.NationalNumber;
            var plus = $"+{example.Region.CallingCode}";
            yield return (plus + digits, "HU");
            yield return (plus + " " + digits[..^1], "HU");
            yield return (plus + digits + "5", "HU");
            if (!example.IsGeographic)
            {
                continue;
            }

            var home = example.Home;
            yield return (digits, home);
            yield return (example.Region.NationalPrefix + digits, home);
            yield return (digits[..^1], home);
            yield return (digits + "5", home);
            foreach (var at in new[] { 0, digits.Length / 2, digits.Length - 1 })
            {
                yield return (digits[..at] + (char)('0' + ((digits[at] - '0' + 3) % 10)) + digits[(at + 1)..], home);
            }

            var written = Util.Parse(plus + digits, home);
            yield return (Util.Format(written, Oracle.PhoneNumberFormat.NATIONAL), home);
            yield return (Util.Format(written, Oracle.PhoneNumberFormat.INTERNATIONAL), home);
        }
    }

    private static string? Disagreement((string Text, string Home) input)
    {
        var mine = PhoneNumber.TryParse(input.Text, input.Home, out var number, out _) ? number : null;
        var theirs = OracleRead(input.Text, input.Home);
        if (mine is null && theirs is null)
        {
            return null;
        }

        if (mine is null || theirs is null)
        {
            return $"\"{input.Text}\" in {input.Home}: Rask {mine?.E164 ?? "refuses"}, libphonenumber {(theirs is null ? "refuses" : Util.Format(theirs, Oracle.PhoneNumberFormat.E164))}";
        }

        var expected = (
            Util.Format(theirs, Oracle.PhoneNumberFormat.E164),
            Util.GetRegionCodeForNumber(theirs),
            Util.GetNumberType(theirs).ToString().Replace("_", string.Empty, StringComparison.Ordinal),
            Util.Format(theirs, Oracle.PhoneNumberFormat.INTERNATIONAL),
            Util.Format(theirs, Oracle.PhoneNumberFormat.NATIONAL));
        var actual = (mine.E164, mine.Region, mine.Type.ToString().ToUpperInvariant(), mine.International, mine.National);
        return expected == actual ? null : $"\"{input.Text}\" in {input.Home}: Rask {actual}, libphonenumber {expected}";
    }

    private static Oracle.PhoneNumber? OracleRead(string text, string home)
    {
        try
        {
            var number = Util.Parse(text, home);
            return Util.IsValidNumber(number) ? number : null;
        }
        catch (Oracle.NumberParseException)
        {
            return null;
        }
    }
}
