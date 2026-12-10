using System.Globalization;

namespace Rask.Core.Tests.Globalization;

/// <summary>
///     What the runtime's culture data answers for the questions the CLDR cars lean on — week data, the metric
///     system, the Hungarian alphabet — as plain <c>key=value</c> lines. Linked into the browser fixture
///     (<c>tests/Rask.Wasm.Fixture.Wasm</c>), so the server leg and the browser leg are asked the same questions.
/// </summary>
public static class CultureProbe
{
    public static IReadOnlyList<string> Answers()
    {
        var lines = new List<string>();
        foreach (var name in new[] { "hu", "hu-HU", "en", "en-US", "en-GB", "de-DE" })
        {
            try
            {
                var format = CultureInfo.GetCultureInfo(name).DateTimeFormat;
                lines.Add($"week.{name}={format.FirstDayOfWeek}/{format.CalendarWeekRule}");
            }
            catch (CultureNotFoundException)
            {
                lines.Add($"week.{name}=missing");
            }
        }

        foreach (var region in new[] { "HU", "US", "GB", "DE" })
        {
            try
            {
                lines.Add($"metric.{region}={new RegionInfo(region).IsMetric}");
            }
            catch (ArgumentException)
            {
                lines.Add($"metric.{region}=missing");
            }
        }

        // Hungarian alphabet: c < cs < d, dz < dzs, ly, sz, zs are letters; a doubled digraph (ccs) is the digraph twice.
        var hu = CultureInfo.GetCultureInfo("hu").CompareInfo;
        string[][] pairs =
        [
            ["cz", "cs"], ["cs", "d"], ["c", "cs"], ["ccs", "cscs"], ["ccs", "cs"], ["csz", "cz"],
            ["dz", "dzs"], ["ddzs", "dzdzs"], ["dzs", "e"], ["dza", "dzs"],
            ["ly", "lly"], ["lly", "lyly"], ["ly", "m"], ["lz", "ly"],
            ["sz", "ssz"], ["ssz", "szsz"], ["sz", "t"], ["sy", "sz"],
            ["zs", "zzs"], ["zzs", "zszs"], ["zs", "zz"], ["zz", "zs"],
            ["o", "ö"], ["ö", "ő"], ["ő", "p"], ["o", "ó"], ["ó", "ö"], ["ö", "ó"], ["u", "ü"], ["ü", "ű"], ["ű", "v"],
            ["a", "á"], ["á", "b"], ["gy", "h"], ["ny", "o"], ["ty", "u"]
        ];
        foreach (var pair in pairs)
        {
            lines.Add($"hu.compare.{pair[0]}.{pair[1]}={Math.Sign(hu.Compare(pair[0], pair[1], CompareOptions.None))}");
        }

        string[] words = ["zsolt", "zoltán", "szabó", "sándor", "csaba", "cukor", "ödön", "őz", "ottó", "dzsem", "dobos", "lyuk", "lapos", "ósz", "öt"];
        var sorted = words.ToArray();
        Array.Sort(sorted, (x, y) => hu.Compare(x, y, CompareOptions.None));
        lines.Add("hu.sorted=" + string.Join(",", sorted));

        lines.Add($"switch.hybrid={(AppContext.TryGetSwitch("System.Globalization.Hybrid", out var hybrid) ? hybrid.ToString() : "absent")}");
        lines.Add($"switch.invariant={(AppContext.TryGetSwitch("System.Globalization.Invariant", out var invariant) ? invariant.ToString() : "absent")}");
        lines.Add($"hu.sortVersion={hu.Version.SortId}");
        lines.Add($"hu.digraphAccent.ignoreNonSpace={Math.Sign(hu.Compare("cs", "CS", CompareOptions.IgnoreCase))}");
        lines.Add($"hu.indexOf.cs.in.ccs={hu.IndexOf("ccs", "cs", CompareOptions.None)}");
        lines.Add($"hu.compare.ignoreNonSpace.a.\u00E1={Math.Sign(hu.Compare("a", "\u00E1", CompareOptions.IgnoreNonSpace))}");
        lines.Add($"hu.compare.ignoreCase.cs.CS={Math.Sign(hu.Compare("cs", "CS", CompareOptions.IgnoreCase))}");
        lines.Add($"normalize.formD.length.\u00E1={"\u00E1".Normalize(System.Text.NormalizationForm.FormD).Length}");
        lines.Add($"normalize.formD.length.\u0151={"\u0151".Normalize(System.Text.NormalizationForm.FormD).Length}");
        lines.Add($"normalize.formKD.length.\u00C6={"\u00C6".Normalize(System.Text.NormalizationForm.FormKD).Length}");
        lines.Add($"en-US.currency.1234.5={1234.5m.ToString("C", CultureInfo.GetCultureInfo("en-US"))}");
        lines.Add($"hu-HU.long.date={new DateTime(2026, 3, 9).ToString("D", CultureInfo.GetCultureInfo("hu-HU"))}");
        return lines;
    }
}
