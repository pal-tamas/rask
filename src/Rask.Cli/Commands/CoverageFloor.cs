using System.Globalization;
using System.Xml.Linq;

namespace Rask.Cli.Commands;

/// <summary>Line and branch coverage, in percent.</summary>
internal readonly record struct Coverage(decimal Line, decimal Branch)
{
    /// <summary>Floored to a tenth — what a baseline holds, so the same tests never fail it by rounding.</summary>
    public Coverage Floored => new(Math.Floor(Line * 10) / 10, Math.Floor(Branch * 10) / 10);

    /// <summary>Whether either figure is under <paramref name="floor"/>'s.</summary>
    public bool IsUnder(Coverage floor) => Line < floor.Line || Branch < floor.Branch;

    /// <summary>The higher of each figure: a floor only rises.</summary>
    public Coverage AtLeast(Coverage floor) => new(Math.Max(Line, floor.Line), Math.Max(Branch, floor.Branch));
}

/// <summary>
/// The tests' coverage held to a floor that only rises: a Cobertura report measured, a baseline read and written —
/// two lines, <c>line=NN.N</c> and <c>branch=NN.N</c> (percent, floored to a tenth).
/// </summary>
internal static class CoverageFloor
{
    /// <summary>The root <c>&lt;coverage&gt;</c> element's counters, as percentages to a hundredth.</summary>
    internal static Coverage Measure(string cobertura)
    {
        var root = XDocument.Parse(cobertura).Root ?? throw new FormatException("The coverage report is empty.");
        return new Coverage(Percent(root, "lines"), Percent(root, "branches"));
    }

    /// <summary>The floor a baseline file holds; a figure it lacks is 0.</summary>
    internal static Coverage Read(string baseline)
    {
        decimal Value(string key) => baseline.Split('\n')
            .Select(static line => line.Trim())
            .Where(line => line.StartsWith(key + "=", StringComparison.Ordinal))
            .Select(line => decimal.Parse(line[(key.Length + 1)..], NumberStyles.Number, CultureInfo.InvariantCulture))
            .LastOrDefault();

        return new Coverage(Value("line"), Value("branch"));
    }

    /// <summary>A baseline file's text.</summary>
    internal static string Write(Coverage floor) =>
        string.Create(CultureInfo.InvariantCulture, $"line={floor.Line:0.0}\nbranch={floor.Branch:0.0}\n");

    private static decimal Percent(XElement root, string counter)
    {
        var covered = Count(root, counter + "-covered");
        var valid = Count(root, counter + "-valid");
        return valid == 0 ? 0 : Math.Round(100m * covered / valid, 2);
    }

    private static long Count(XElement root, string attribute) =>
        long.TryParse((string?)root.Attribute(attribute), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;
}
