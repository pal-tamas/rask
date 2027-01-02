namespace Rask.Values;

/// <summary>A country's IBAN form, as SWIFT's IBAN Registry gives it.</summary>
/// <param name="Code">The ISO 3166-1 prefix: <c>HU</c>.</param>
/// <param name="Bban">The BBAN, one letter a position: <c>n</c> a digit, <c>a</c> a capital letter, <c>c</c> either.</param>
/// <param name="BankStart">Where the bank identifier starts in the BBAN, from 0.</param>
/// <param name="BankLength">How long the bank identifier is; 0 where the registry names none.</param>
/// <param name="BranchStart">Where the branch identifier starts in the BBAN, from 0.</param>
/// <param name="BranchLength">How long the branch identifier is; 0 where the registry names none.</param>
/// <param name="Example">The registry's example, in its electronic form: <c>HU42117730161111101800000000</c>.</param>
internal sealed record IbanCountry(string Code, string Bban, int BankStart, int BankLength, int BranchStart, int BranchLength, string Example)
{
    /// <summary>How long an IBAN of the country is: its prefix, two check digits and its BBAN.</summary>
    public int Length => Bban.Length + 4;
}
