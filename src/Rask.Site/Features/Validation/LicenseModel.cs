using System.Text.RegularExpressions;
using Rask.Values;

namespace Rask.Site.Features;

public sealed partial class LicenseModel : IRules
{
    public string Code { get; set; } = "";

    // The format is the model's own rule. An empty code is the field's inline rule to refuse, so this one lets it pass.
    public async IAsyncEnumerable<Problem> Rules()
    {
        if (Code.Length > 0 && !Format().IsMatch(Code))
        {
            yield return Problem.At(Code, "Use the ABC-123 format.");
        }
    }

    [GeneratedRegex(@"^[A-Z]{3}-\d{3}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Format();
}
