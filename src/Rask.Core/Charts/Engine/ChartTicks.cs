namespace Rask.Core;

/// <summary>Which numbers an axis names, and which of its names have room: recharts 3.8's <c>getNiceTickValues</c> and <c>getTicks</c> (MIT, see THIRD-PARTY-NOTICES.txt).</summary>
internal static class ChartTicks
{
    /// <summary><paramref name="count" /> round numbers with <paramref name="min" /> and <paramref name="max" /> between the first and the last.</summary>
    internal static double[] Nice(double min, double max, int count)
    {
        count = Math.Max(count, 2);
        var (low, high) = ((decimal)min, (decimal)max);
        if (low == high)
        {
            // One value: whole numbers around it, or, under 1, steps of its own size.
            var step = low != decimal.Truncate(low) && Math.Abs(low) < 1 ? Power(Digits((double)low) - 1) : 1;
            var middle = low == 0 ? (count - 1) / 2 : decimal.Floor(low / step) * step;
            return [.. Enumerable.Range(0, count).Select(i => (double)(middle + ((i - ((count - 1) / 2)) * step)))];
        }

        var correction = -1;
        while (true)
        {
            correction++;
            var step = Step((high - low) / (count - 1), correction);
            var middle = low <= 0 && high >= 0 ? 0 : ((low + high) / 2) - ((low + high) / 2 % step);
            var (below, above) = ((int)decimal.Ceiling((middle - low) / step), (int)decimal.Ceiling((high - middle) / step));
            var missing = count - (below + above + 1);
            if (missing < 0)
            {
                continue;
            }

            (below, above) = high > 0 ? (below, above + missing) : (below + missing, above);
            return [.. Enumerable.Range(-below, below + above + 1).Select(i => (double)(middle + (i * step)))];
        }
    }

    private static decimal Step(decimal rough, int correction)
    {
        var digits = Digits((double)rough);
        var (size, part) = (Power(digits), digits != 1 ? 0.05m : 0.1m);
        return (decimal.Ceiling(rough / size / part) + correction) * part * size;
    }

    private static int Digits(double value) => value == 0 ? 1 : (int)Math.Floor(Math.Log10(Math.Abs(value))) + 1;

    private static decimal Power(int digits) => digits >= 0 ? (decimal)Math.Pow(10, digits) : 1 / (decimal)Math.Pow(10, -digits);

    /// <summary>
    ///     The names there is room for between <paramref name="start" /> and <paramref name="end" />, from the last one back (<c>preserveEnd</c>), and where each stands: the
    ///     last one is moved in where it would pass the end.
    /// </summary>
    internal static List<(int Index, double At)> Shown(IReadOnlyList<double> places, Func<int, double> size, double start, double end, double gap)
    {
        var shown = new List<(int, double)>();
        var sign = places.Count < 2 ? 1 : Math.Sign(places[1] - places[0]);
        (start, end) = sign < 0 ? (end, start) : (start, end);
        for (var i = places.Count - 1; i >= 0; i--)
        {
            var (at, half) = (places[i], sign * size(i) / 2);
            if (i == places.Count - 1)
            {
                var over = sign * (at + half - end);
                at = over > 0 ? at - (over * sign) : at;
            }

            if (sign * (at - half - start) >= 0 && sign * (at + half - end) <= 0)
            {
                end = at - half - (sign * gap);
                shown.Add((i, at));
            }
        }

        shown.Reverse();
        return shown;
    }
}
