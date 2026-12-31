using System.Globalization;
using System.Text.RegularExpressions;

namespace Rask.Benchmarks;

/// <summary>
///     Measures the client runtimes Rask serves — the two every page loads and the behaviour hooks a page loads
///     on demand — and gates them against a committed baseline.
/// </summary>
/// <remarks>
///     <para>
///         Nothing measured the shipped client JS before this. <see cref="BundleSizeReport" /> walks a
///         published WASM <c>_framework/</c> and prints a table, and its own baseline README says it has
///         no committed numbers — so <c>rask.js</c> could double and every gate in the repository would
///         stay green.
///     </para>
///     <para>
///         That mattered enough to fix when the browser layer was split out of <c>rask-api.ts</c> into
///         one module per API. Splitting a file esbuild used to see as a single unit into thirty-odd is
///         exactly the change that moves a bundle — in either direction, since tree-shaking now has
///         boundaries to work with — and "we think it is about the same" is not a measurement.
///     </para>
///     <para>
///         RELEASE only, deliberately. Debug bundles are unminified, so a comment moves the number and
///         the gate would cry regression over prose. The Release bundle changes when the CODE changes,
///         which is what a size gate should track.
///     </para>
///     <para>
///         Invoke:
///         <code>
///         dotnet build -c Release src/Rask.Server &amp;&amp; dotnet build -c Release src/Rask.Wasm
///         dotnet run -c Release --project tests/Rask.Benchmarks -- client-bundle-size [--check]
///         </code>
///     </para>
/// </remarks>
internal static partial class ClientBundleSizeReport
{
    /// <summary>Tolerated growth before the gate fails, as a fraction of the baseline.</summary>
    /// <remarks>
    ///     Not zero, unlike the payload-bytes gate. That one measures a deterministic wire encoding; this
    ///     measures esbuild's output, which can shift by a handful of bytes on a minifier version bump
    ///     that no one in this repository chose. Two percent is far below the regression worth catching
    ///     — a module accidentally pulled into the wrong bundle, or tree-shaking silently stopping — and
    ///     far above that noise.
    /// </remarks>
    private const double Tolerance = 0.02;

    /// <summary>What the script of one component may weigh, minified.</summary>
    /// <remarks>
    ///     Only a page drawing that component downloads it, so it is held to a ceiling rather than to its own last size
    ///     while the kit is being built. When the kit is packed each gets a row in the baseline, as the three below have
    ///     (<c>HookBundleContractTests</c> fails until it does), and is held to that from then on.
    /// </remarks>
    private const long ComponentCeiling = 32_000;

    private static string BaselinePath => Path.Combine(AppContext.BaseDirectory, "Baselines", "client-bundle-size.csv");

    private sealed record Bundle(string Name, string Path);

    private static readonly Bundle[] _bundles =
    [
        new("rask.js", Path.Combine("src", "Rask.Server", "obj", "Release", "net11.0", "rask.js")),
        new("rask.wasm.js", Path.Combine("src", "Rask.Wasm", "Browser", "rask.wasm.js")),

        // The behaviour hooks most pages ask for (rask-hook-loader.ts); a component's own are held below. Tracked so
        // that what left the two runtimes above is still counted somewhere: a hook that grows shows up here,
        // and a hook that slips back into a runtime shows up there. One line for both hosts — the Server host
        // embeds the same bytes the WASM host serves.
        new("rask-hooks.js", Path.Combine("src", "Rask.Wasm", "Browser", "rask-hooks.js")),
    ];

    public static int Run(string[] args)
    {
        var check = args.Contains("--check", StringComparer.Ordinal);
        var root = RepositoryRoot();
        if (root is null)
        {
            Console.Error.WriteLine("::error::Could not locate the repository root (no Rask.slnx above this directory).");
            return 1;
        }

        var measured = new List<(string Name, long Bytes)>();
        foreach (var bundle in _bundles)
        {
            var path = Path.Combine(root, bundle.Path);
            if (!File.Exists(path))
            {
                Console.Error.WriteLine($"::error::{bundle.Name} is missing at {path}.");
                Console.Error.WriteLine(
                    "    Build both hosts in RELEASE first — a Debug build writes an unminified bundle to");
                Console.Error.WriteLine(
                    "    the same path, which would be measured as an enormous regression.");
                return 1;
            }

            // A Debug bundle is unminified, and rask.wasm.js is written to a SOURCE directory both
            // configurations share — so the file on disk is whichever one built last, no matter which
            // configuration was asked for a moment ago. Measuring that reports a regression of tens of
            // kilobytes which does not exist, and the first version of this gate did exactly that
            // after a browser E2E gate had built Debug in between.
            //
            // esbuild --minify emits one line. Refusing here turns a confusing phantom regression into
            // a sentence naming the cause.
            if (!IsMinified(path))
            {
                Console.Error.WriteLine($"::error::{bundle.Name} is not minified, so it is a DEBUG build.");
                Console.Error.WriteLine(
                    "    Delete it and rebuild in Release — scripts/run-benchmarks-local.sh does that, and");
                Console.Error.WriteLine(
                    "    the deletion is required: MSBuild's up-to-date stamp is per-configuration while");
                Console.Error.WriteLine(
                    "    this output path is not, so a Release build after a Debug one is skipped.");
                return 1;
            }

            measured.Add((bundle.Name, new FileInfo(path).Length));
        }

        Console.WriteLine();
        Console.WriteLine("Client runtime bundles (Release, minified):");
        foreach (var (name, bytes) in measured)
        {
            Console.WriteLine($"  {name,-16} {bytes,9:N0} bytes");
        }

        var heavy = ComponentScripts(root, measured);
        return heavy is null ? 1 : check ? Math.Max(CheckAgainstBaseline(root, measured), heavy.Value) : 0;
    }

    // Prints what each component's own hook script weighs: null when one cannot be measured, 1 when one is over the ceiling.
    // One the baseline has a row for is added to `measured`, to be held to it as well.
    private static int? ComponentScripts(string root, List<(string Name, long Bytes)> measured)
    {
        var rows = ParseBaseline(BaselinePath);
        var folder = Path.Combine(root, "src", "Rask.Wasm", "Browser", "rask-hooks");
        var scripts = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.js") : [];
        var hooks = Path.Combine(root, "src", "Rask.Core", "Resources", "rask-hooks");
        string[] sources = [.. Directory.GetFiles(hooks, "*.ts"), .. Directory.GetFiles(Path.Combine(hooks, "alone"), "*.ts")];
        if (scripts.Length != sources.Length)
        {
            Console.Error.WriteLine($"::error::{folder} holds {scripts.Length} scripts for {sources.Length} sources: build src/Rask.Wasm in Release first.");
            return null;
        }

        Console.WriteLine();
        Console.WriteLine($"Component scripts (each only where it is drawn, at most {ComponentCeiling:N0} bytes):");
        var result = 0;
        foreach (var script in scripts.Order(StringComparer.Ordinal))
        {
            var bytes = new FileInfo(script).Length;
            Console.WriteLine($"  {Path.GetFileNameWithoutExtension(script),-16} {bytes,9:N0} bytes{(bytes > ComponentCeiling ? "  TOO BIG" : "")}");
            result = bytes > ComponentCeiling ? 1 : result;
            var name = $"rask-hooks/{Path.GetFileName(script)}";
            if (rows.ContainsKey(name))
            {
                measured.Add((name, bytes));
            }
        }

        if (result != 0)
        {
            Console.Error.WriteLine("::error::A component's script is over its ceiling. Split what not every page drawing it needs into a script of its own.");
        }

        return result;
    }

    private static int CheckAgainstBaseline(string root, List<(string Name, long Bytes)> measured)
    {
        var baselinePath = BaselinePath;
        if (!File.Exists(baselinePath))
        {
            Console.Error.WriteLine($"::error::Baseline not found at {baselinePath}");
            return 1;
        }

        var baseline = ParseBaseline(baselinePath);
        var regressed = false;
        var improved = false;

        Console.WriteLine();
        Console.WriteLine($"Regression check vs Baselines/client-bundle-size.csv (±{Tolerance:P0}):");

        foreach (var (name, bytes) in measured)
        {
            if (!baseline.TryGetValue(name, out var baselineBytes))
            {
                Console.Error.WriteLine(
                    $"::error::Bundle '{name}' is missing from the baseline — add it, so a new bundle "
                    + "cannot ship ungated.");
                regressed = true;
                continue;
            }

            var delta = bytes - baselineBytes;
            var budget = (long)(baselineBytes * (1 + Tolerance));
            var status = bytes > budget ? "REGRESSED"
                : delta < -(long)(baselineBytes * Tolerance) ? "improved"
                : "ok";

            Console.WriteLine(
                $"  {name,-16} {bytes,9:N0}  baseline {baselineBytes,9:N0}  {delta,+9:N0}  {status}");

            if (status == "REGRESSED")
            {
                regressed = true;
            }
            else if (status == "improved")
            {
                improved = true;
            }
        }

        // Unknown names in the baseline mean a bundle was renamed or dropped and the file was not
        // updated with it — which would leave the replacement ungated while the file looked maintained.
        foreach (var name in baseline.Keys.Where(k => measured.All(m => m.Name != k)))
        {
            Console.Error.WriteLine(
                $"::error::Baseline lists '{name}', which was not measured. Remove it, or fix the path.");
            regressed = true;
        }

        if (regressed)
        {
            Console.Error.WriteLine();
            Console.Error.WriteLine(
                "::error::A client bundle grew past its budget. That is worth understanding before it "
                + "ships: every visitor downloads this file. If the growth is intended, refresh "
                + "Baselines/client-bundle-size.csv in the same commit and say why.");
            return 1;
        }

        if (improved)
        {
            Console.WriteLine();
            Console.WriteLine(
                "A bundle shrank past the tolerance. Refresh Baselines/client-bundle-size.csv so the "
                + "file keeps tracking reality — a stale baseline stops being a gate.");
        }

        return 0;
    }

    /// <summary>
    ///     Whether a bundle looks like esbuild's minified output rather than a Debug build.
    /// </summary>
    /// <remarks>
    ///     Line count, because that is the difference that cannot be faked by a comment: <c>--minify</c>
    ///     emits the whole bundle on one line. A couple of lines are tolerated for a trailing newline or
    ///     a sourcemap comment; a Debug bundle has thousands.
    /// </remarks>
    private static bool IsMinified(string path)
    {
        var lines = 0;
        using var reader = new StreamReader(path);
        while (reader.ReadLine() is not null && lines < 8)
        {
            lines++;
        }

        return lines < 8;
    }

    /// <summary>The baseline for each bundle: its row in the newest-dated block of the file.</summary>
    /// <remarks>
    ///     <para>
    ///         The file is a log — each refresh appends a comment that opens with its date, then a
    ///         <c>bundle,bytes</c> block — and <c>.gitattributes</c> merges it with git's <c>union</c> driver, so
    ///         two branches that each append a block both land without a conflict, in whichever order the
    ///         merge happened to take them. "The last row wins" would make the gate depend on that order.
    ///     </para>
    ///     <para>
    ///         So a row is dated by the first <c>yyyy-MM-dd</c> of the comment above it (an undated comment
    ///         keeps the date before it), the newest date wins, and two rows of the same date — two branches
    ///         that landed the same day — keep the larger: each measured only its own growth, so the tree that
    ///         merges both is at least the larger of the two.
    ///     </para>
    /// </remarks>
    private static Dictionary<string, long> ParseBaseline(string path)
    {
        var rows = new Dictionary<string, (DateOnly Date, long Bytes)>(StringComparer.Ordinal);
        var date = DateOnly.MinValue;
        var inComment = false;
        var dated = false;

        foreach (var line in File.ReadAllLines(path))
        {
            if (line.StartsWith('#'))
            {
                dated &= inComment;
                inComment = true;
                if (!dated && FirstDate(line) is { } stamped)
                {
                    date = stamped;
                    dated = true;
                }

                continue;
            }

            inComment = false;
            if (line.Length == 0 || line.StartsWith("bundle,", StringComparison.Ordinal))
            {
                continue;
            }

            var parts = line.Split(',');
            if (parts.Length < 2
                || !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes))
            {
                continue;
            }

            var name = parts[0].Trim();
            if (!rows.TryGetValue(name, out var kept) || date > kept.Date || (date == kept.Date && bytes > kept.Bytes))
            {
                rows[name] = (date, bytes);
            }
        }

        return rows.ToDictionary(row => row.Key, row => row.Value.Bytes, StringComparer.Ordinal);
    }

    private static DateOnly? FirstDate(string line)
    {
        var match = IsoDate().Match(line);
        return match.Success
            && DateOnly.TryParseExact(match.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
    }

    // The committed baseline only, read once per run: no wall-clock budget to fail a slow machine on.
    [GeneratedRegex(@"\b\d{4}-\d{2}-\d{2}\b", RegexOptions.None, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex IsoDate();

    private static string? RepositoryRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Rask.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir;
    }
}
