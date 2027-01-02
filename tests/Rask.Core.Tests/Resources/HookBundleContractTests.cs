using System.Text.RegularExpressions;
using Rask.Server.Http;

namespace Rask.Core.Tests.Resources;

/// <summary>
///     Source-level contract: the behaviour hooks stay OUT of the runtimes every page loads, and the loader that
///     fetches them knows every attribute a hook answers to.
/// </summary>
/// <remarks>
///     <para>
///         The hooks are scripts of their own (<c>rask-hooks.ts</c>, and a file of <c>rask-hooks/</c> for what one
///         component needs), loaded when a page first carries one of the attributes listed in <c>rask-hook-table.ts</c>. Two things can silently undo that, and neither
///         fails a build: a runtime module importing a hook module puts it back in every page's download, and a
///         hook that answers to an attribute the loader has never heard of is a hook that never loads on a page
///         carrying only that attribute.
///     </para>
///     <para>
///         Structural, like its neighbours here: the entry points boot a transport against a live document. The
///         behavioural proof — no request without a hook, one with — is <c>RuntimeHookLoadingTests</c> in
///         <c>Rask.Server.E2E.Tests</c>.
///     </para>
/// </remarks>
public partial class HookBundleContractTests
{
    private static readonly string _repoRoot = LocateRepoRoot();
    private static readonly string _resources = Path.Combine(_repoRoot, "src", "Rask.Core", "Resources");

    // Named by a hook, and not a reason to load one: read on or inside an element that carries a listed
    // attribute, written by a hook, or the runtime's own.
    private static readonly Dictionary<string, string> _notAReasonToLoad = new(StringComparer.Ordinal)
    {
        ["data-rask-discloses"] = "inside a data-rask-disclosure",
        ["data-rask-hover-if"] = "on a data-rask-hover",
        ["data-rask-hover-delay"] = "on a data-rask-hover",
        ["data-rask-bar-item"] = "inside a data-rask-bar",
        ["data-rask-pressed-one"] = "around a data-rask-pressed",
        ["data-rask-slider-thumb"] = "inside a data-rask-slider",
        ["data-rask-panel"] = "inside a data-rask-resizable",
        ["data-rask-slides-align"] = "on a data-rask-slides",
        ["data-rask-slides-loop"] = "on a data-rask-slides",
        ["data-rask-slides-autoplay"] = "on a data-rask-slides",
        ["data-rask-slides-view"] = "inside a data-rask-slides",
        ["data-rask-slides-go"] = "inside a data-rask-slides",
        ["data-rask-slides-said"] = "inside a data-rask-slides",
        ["data-rask-messages-view"] = "inside a data-rask-messages",
        ["data-rask-messages-content"] = "inside a data-rask-messages",
        ["data-rask-messages-to"] = "inside a data-rask-messages",
        ["data-rask-messages-behavior"] = "on a data-rask-messages-to button",
        ["data-rask-messages-go"] = "on a data-rask-messages",
        ["data-rask-messages-scrollable"] = "inside a data-rask-messages",
        ["data-rask-messages-visible"] = "inside a data-rask-messages",
        ["data-rask-chart-part"] = "inside a data-rask-chart",
        ["data-rask-chart-row"] = "inside a data-rask-chart",
        ["data-rask-chart-tip"] = "inside a data-rask-chart",
        ["data-rask-chart-tips"] = "inside a data-rask-chart",
        ["data-rask-questionnaire-now"] = "inside a data-rask-questionnaire",
        ["data-rask-questionnaire-status"] = "inside a data-rask-questionnaire",
        ["data-rask-questionnaire-state"] = "inside a data-rask-questionnaire",
        ["data-rask-questionnaire-words"] = "on a data-rask-questionnaire",
        ["data-rask-copied"] = "on a data-rask-copy button",
        ["data-rask-resize"] = "inside a data-rask-resizable",
        ["data-rask-sidebar-remembered"] = "on a data-rask-sidebar",
        ["data-rask-open-mark"] = "on a popover, which is what loads the hooks",
        ["data-rask-place"] = "on a popover, which is what loads the hooks",
        ["data-rask-placed"] = "written by the place hook",
        ["data-rask-modal-focus"] = "on a data-rask-modal dialog, which is what loads the hooks",
        ["data-rask-modal-shown"] = "a field inside a lazy data-rask-modal dialog, which is what loads the hooks",
        ["data-rask-segment"] = "inside a data-rask-segments",
        ["data-rask-plot-area"] = "inside a data-rask-plot",
        ["data-rask-plot-row"] = "inside a data-rask-plot",
        ["data-rask-plot-tooltip"] = "inside a data-rask-plot",
        ["data-rask-plot-text"] = "inside a data-rask-plot",
        ["data-rask-plot-frame"] = "inside a data-rask-plot",
        ["data-rask-plot-axis"] = "on a data-rask-plot-area",
        ["data-rask-drag-inset"] = "on a data-rask-drag",
        ["data-rask-focus-target"] = "inside a data-rask-focus-follows",
        ["data-rask-carousel-track"] = "inside a data-rask-carousel",
        ["data-rask-carousel-indicators"] = "inside a data-rask-carousel or a data-rask-carousel-controls",
        ["data-rask-dismiss-after"] = "the runtime's own countdown (rask-dom.ts); a data-rask-dismiss-scope holds it",
        ["data-rask-searching"] = "written by the command hook",
        ["data-rask-day-typed"] = "beside a data-rask-calendar",
        ["data-rask-measuring"] = "written by the stack hook",
        ["data-rask-settling"] = "written by the stack hook",
        ["data-rask-menu-cursor"] = "on a role=menu, which is what loads the hooks",
        ["data-rask-keep-open"] = "on or inside a role=menu, which is what loads the hooks",
        ["data-rask-list-text"] = "on a row of a data-rask-list",
        ["data-rask-list-keywords"] = "on a row of a data-rask-list",
        ["data-rask-list-says"] = "on a row of a data-rask-list",
        ["data-rask-list-keep"] = "on a row of a data-rask-list",
        ["data-rask-list-create"] = "on a row of a data-rask-list",
        ["data-rask-list-empty"] = "inside a data-rask-list",
        ["data-rask-list-group"] = "inside a data-rask-list",
        ["data-rask-list-remove"] = "inside a data-rask-list",
        ["data-rask-list-value"] = "on a row of a data-rask-list or a data-rask-list-own",
        ["data-rask-list-clear"] = "inside a data-rask-list",
        ["data-rask-list-shows"] = "inside a data-rask-list",
        ["data-rask-list-faces"] = "inside a data-rask-list",
        ["data-rask-list-face"] = "inside a data-rask-list's data-rask-list-faces",
        ["data-rask-list-window"] = "inside a data-rask-list",
        ["data-rask-list-picked"] = "inside a data-rask-list, beside data-rask-list-window",
        ["data-rask-list-sought"] = "inside a data-rask-list, beside data-rask-list-window",
        ["data-rask-list-seek"] = "inside a data-rask-list",
        ["data-rask-list-shut"] = "inside a data-rask-list",
        ["data-rask-list-opens"] = "inside a data-rask-list",
        ["data-rask-list-sent"] = "inside a data-rask-list",
        ["data-rask-list-tick"] = "inside a data-rask-list's data-rask-list-sent",
        ["data-rask-list-chip"] = "inside a data-rask-list's data-rask-list-sent",
        ["data-rask-list-chips"] = "inside a data-rask-list",
        ["data-rask-list-words"] = "inside a data-rask-list",
        ["data-rask-list-coming"] = "written by the list hook itself",
        ["data-rask-list-count"] = "inside a data-rask-list's faces",
        ["data-rask-list-pills"] = "inside a data-rask-list's faces",
        ["data-rask-list-pill"] = "inside a data-rask-list's faces",
        ["data-rask-list-blank"] = "inside a data-rask-list's faces",
        ["data-rask-list-posts"] = "inside a data-rask-list: the box of the fields a form posts",
        ["data-rask-bind-on"] = "the runtime's own mark of when a field is sent (rask-input.ts); on a data-rask-list's bound field here",
        ["data-rask-opaque"] = "the morph's own mark; on the pills of a data-rask-list",
        ["data-rask-on-click"] = "the runtime's own handler mark; the list hook leaves a press on one to it",
        ["data-rask-on-pause"] = "the runtime's own pause mark (rask-input.ts); the list hook ends a pending one as it rewrites the field",
        ["data-rask-on-input"] = "the runtime's own input mark; the list hook tells such a field what it rewrote in it",
        ["data-rask-tabs"] = "on a role=tablist, which is what loads the hooks",
        ["data-rask-match"] = "inside a data-rask-command",
        ["data-rask-command-empty"] = "inside a data-rask-command",
        ["data-rask-tab"] = "inside a role=tablist, which is what loads the hooks",
        ["data-rask-locked"] = "written by the lock hook",
        ["data-rask-gutter"] = "written by the lock hook",
        ["data-rask-managed"] = "the morph's own mark",
        ["data-rask-saved"] = "on a data-rask-confirm-leave",
        ["data-rask-edited"] = "on a data-rask-confirm-leave",
        ["data-rask-unguarded"] = "on or around a field inside a data-rask-confirm-leave",
        ["data-rask-leave"] = "the parts of Ui.ConfirmLeave's dialog, which a data-rask-confirm-leave asks in",
        ["data-rask-confirm"] = "the runtime's own question (rask-confirm.ts); the hook only answers it in Ui.Confirm's dialog",
        ["data-rask-confirm-heading"] = "beside a data-rask-confirm: the title Ui.Confirm's dialog shows over that question",
        ["data-rask-confirm-default"] = "on the title of Ui.Confirm's dialog: the layout's, for a question with none of its own",
        ["data-rask-confirm-tone"] = "on Ui.Confirm's yes: the look it is drawn in",
        ["data-rask-confirm-other"] = "on Ui.Confirm's yes: the other look's classes, for a question from code that asks in it",
        ["data-rask-unread"] = "written by the segments hook on its own bound field",
        ["data-rask-on-edit"] = "the runtime's own first-key mark (rask-input.ts); on a data-rask-segments here",
        ["data-rask-time-start"] = "inside a data-rask-time-list",
        ["data-rask-color-part"] = "inside a data-rask-color",
        ["data-rask-date"] = "the browser's own date field, inside a data-rask-calendar",
        ["data-rask-color-says"] = "on a data-rask-color",
        ["data-rask-color-refuses"] = "on a data-rask-color",
        ["data-rask-calendar-part"] = "inside a data-rask-calendar",
        ["data-rask-calendar-days"] = "on the box of a calendar's own days inside a data-rask-calendar",
        ["data-rask-calendar-range"] = "on a preset row inside a data-rask-calendar",
        ["data-rask-calendar-slot"] = "on a datetime picker's time part inside a data-rask-calendar",
        ["data-rask-loading"] = "the runtime's own loading mark (rask-loading.ts); the skeleton hook reads it on a control by a data-rask-skeleton",
        ["data-rask-on-load"] = "the runtime's own handler mark (rask-events.ts); on a data-rask-lazy here",
        ["data-rask-dismiss"] = "a toast's cross, inside a data-rask-toaster",
        ["data-rask-toaster-said"] = "inside a data-rask-toaster, which is what loads the hooks",
        ["data-rask-navigation-panel"] = "inside a data-rask-navigation, which is what loads the hooks",
        ["data-rask-drawer-stays"] = "on a data-rask-drawer, which is what loads the hooks",
        ["data-rask-drawer-snaps"] = "on a data-rask-drawer, which is what loads the hooks",
        ["data-rask-drawer-snap"] = "on a data-rask-drawer, which is what loads the hooks",
        ["data-rask-drawer-sequential"] = "on a data-rask-drawer, which is what loads the hooks",
        ["data-rask-drawer-snapped"] = "the hidden field in a data-rask-drawer the page hears its height by",
        ["data-rask-otp-submit"] = "on a data-rask-otp group, which is what loads the hooks",
        ["data-rask-key"] = "every keyed row's; the runtime asks for rows.ts itself when one goes that held focus (rask-row-focus.ts)",
        ["data-rask-virtual-to"] = "on a data-rask-virtual spacer, which is what loads the hooks",
        ["data-rask-virtual-anchor"] = "on a data-rask-virtual spacer, which is what loads the hooks",
        ["data-rask-on-scroll"] = "the runtime's own scroll mark (rask-input.ts); the box around a data-rask-virtual spacer",
    };

    [Fact]
    public void Every_attribute_a_hook_module_names_is_one_that_loads_a_script()
    {
        var known = Table().SelectMany(script => script.Value).ToHashSet(StringComparer.Ordinal);

        var unknown = Table().Keys
            .SelectMany(script => Named(script).Select(attribute => (Script: script, Attribute: attribute)))
            .Where(named => !known.Contains(named.Attribute) && !_notAReasonToLoad.ContainsKey(named.Attribute))
            .Select(named => $"{Path.GetFileName(FileOf(named.Script))}: {named.Attribute}")
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            unknown.Count == 0,
            "A hook module names an attribute rask-hook-table.ts does not list, so a page carrying only that "
            + "attribute never loads the hooks. Add it to HOOKS (and to HookBundleTag.Scripts), or to "
            + "this test's list of attributes that are not a reason to load, with why:" + Environment.NewLine
            + string.Join(Environment.NewLine, unknown));
    }

    [Fact]
    public void Every_attribute_loads_the_script_that_names_it()
    {
        var stale = Table()
            .SelectMany(script => script.Value.Except(Named(script.Key), StringComparer.Ordinal).Select(attribute => $"{attribute}: {Path.GetFileName(FileOf(script.Key))}"))
            .Where(line => !line.StartsWith("popover", StringComparison.Ordinal) && !line.StartsWith("commandfor", StringComparison.Ordinal)
                && !line.StartsWith("role", StringComparison.Ordinal) && !line.StartsWith("aria-", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            stale.Count == 0,
            "rask-hook-table.ts loads a script for an attribute that script does not mention: " + string.Join(", ", stale));
    }

    [Fact]
    public void Every_file_of_the_folder_is_a_script_the_table_loads()
    {
        var files = Directory.EnumerateFiles(Path.Combine(_resources, "rask-hooks"), "*.ts").Select(Path.GetFileNameWithoutExtension);

        Assert.Equal(files.Order(StringComparer.Ordinal), Table().Keys.Where(name => name.Length > 0).Order(StringComparer.Ordinal));
    }

    // A part of the runtime few pages ask for: it leans on nothing, so it comes without rask-hooks.js.
    [Fact]
    public void Every_script_that_stands_alone_is_named_and_imports_nothing_of_the_runtimes()
    {
        var folder = Path.Combine(_resources, "rask-hooks", "alone");
        var files = Directory.EnumerateFiles(folder, "*.ts").ToList();

        var above = files.SelectMany(file => Reachable(file)).Where(file => !file.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal));

        Assert.Equal(files.Select(file => Path.GetFileNameWithoutExtension(file)!).Order(StringComparer.Ordinal), Alone().Order(StringComparer.Ordinal));
        Assert.Empty(above);
    }

    [Fact]
    public void The_server_writes_the_same_scripts_for_the_same_attributes_in_the_same_order()
    {
        var server = HookBundleTag.Scripts.Select(script => $"{script.Name}: {string.Join(' ', script.Attributes.Order(StringComparer.Ordinal))}");

        Assert.Equal(Table().Select(script => $"{script.Key}: {string.Join(' ', script.Value.Order(StringComparer.Ordinal))}").Concat(Alone().Select(name => $"{name}: ")), server);
    }

    // What stands above the folder is rask-hooks.js's copy, answered by `need`; what stands in lib/ is built in. A script
    // that imported another would run that one's listeners a second time.
    [Fact]
    public void A_components_script_imports_the_shared_modules_and_its_own_parts_only()
    {
        var entry = File.ReadAllText(Path.Combine(_resources, "rask-hooks.ts"));
        var shared = SharedModule().Matches(entry[entry.IndexOf("const shared", StringComparison.Ordinal)..]).Select(match => match.Groups[1].Value + ".ts").ToHashSet(StringComparer.Ordinal);
        var parts = Path.Combine(_resources, "rask-hooks", "lib");

        var wrong = Table().Keys.Where(name => name.Length > 0)
            .SelectMany(name => ReachableInTheFolder(FileOf(name)).Where(file => !string.Equals(file, FileOf(name), StringComparison.Ordinal)).Select(file => (Name: name, File: file)))
            .Where(import => !string.Equals(Path.GetDirectoryName(import.File), parts, StringComparison.Ordinal)
                && !(string.Equals(Path.GetDirectoryName(import.File), _resources, StringComparison.Ordinal) && shared.Contains(Path.GetFileName(import.File))))
            .Select(import => $"{import.Name}: {Path.GetFileName(import.File)}")
            .ToList();

        Assert.NotEmpty(shared);
        Assert.True(wrong.Count == 0, "A script of rask-hooks/ imports what rask-hooks.js does not hand over (`shared` in rask-hooks.ts): " + string.Join(", ", wrong));
    }

    // Until the kit is packed its scripts still grow with it and share one ceiling (ClientBundleSizeReport). Packed, each is
    // held to a size of its own: measure them (`client-bundle-size`) and append a block with a row for each.
    [Fact]
    public void Once_the_kit_is_packed_every_components_script_has_a_size_of_its_own_in_the_baseline()
    {
        var kit = File.ReadAllText(Path.Combine(_repoRoot, "src", "Rask.Ui", "Rask.Ui.csproj"));
        var baseline = File.ReadAllLines(Path.Combine(_repoRoot, "tests", "Rask.Benchmarks", "Baselines", "client-bundle-size.csv"));

        var unmeasured = Table().Keys.Concat(Alone()).Where(name => name.Length > 0 && !baseline.Any(row => row.StartsWith($"rask-hooks/{name}.js,", StringComparison.Ordinal))).ToList();

        Assert.True(
            kit.Contains("<IsPackable>false</IsPackable>", StringComparison.Ordinal) || unmeasured.Count == 0,
            "Rask.Ui is packed, and these scripts have no row in client-bundle-size.csv: " + string.Join(", ", unmeasured));
    }

    [Fact]
    public void The_developer_panels_frame_which_has_no_loader_carries_every_script()
    {
        var frame = File.ReadAllText(Path.Combine(_repoRoot, "src", "Rask.DevTools", "Resources", "rask-devtools-frame.ts"));

        var missing = Table().Keys.Where(name => !frame.Contains($"import \"../../Rask.Core/Resources/rask-hooks{(name.Length == 0 ? "" : "/" + name)}.js\";", StringComparison.Ordinal));

        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("src/Rask.Server/Resources/rask.ts")]
    [InlineData("src/Rask.Wasm/Resources/rask.wasm.ts")]
    public void No_module_a_runtime_imports_is_a_hook_module(string entry)
    {
        var hooks = HookModules().Select(module => Path.Combine(_resources, module)).ToHashSet(StringComparer.Ordinal);

        var reached = Reachable(Path.Combine(_repoRoot, entry));

        Assert.Contains(Path.Combine(_resources, "rask-hook-loader.ts"), reached);
        Assert.DoesNotContain(reached, module => hooks.Contains(module) || module.StartsWith(Path.Combine(_resources, "rask-hooks"), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("src/Rask.Server/Resources/rask.ts")]
    [InlineData("src/Rask.Wasm/Resources/rask.wasm.ts")]
    public void The_only_module_the_hooks_and_a_runtime_both_carry_is_the_one_that_shares_through_the_seam(string entry)
    {
        var runtime = Reachable(Path.Combine(_repoRoot, entry));

        var inBoth = Table().Keys.SelectMany(name => Reachable(FileOf(name))).Distinct(StringComparer.Ordinal)
            .Intersect(runtime, StringComparer.Ordinal).Select(Path.GetFileName).ToList();

        Assert.True(
            inBoth is ["rask-owned.ts"],
            "Each bundle gets its OWN copy of a module both import, so whatever that module keeps — the installed "
            + "host (rask-host.ts), dirty fields (rask-morph.ts), what is loading (rask-loading.ts), the socket — "
            + "exists twice, and the hooks' copy is the one nobody set up. A hook module imports hook modules, "
            + "rask-bound.ts and rask-owned.ts only; what it needs from the runtime goes on the seam in "
            + "rask-owned.ts. In both bundles: "
            + string.Join(", ", inBoth));
    }

    [Fact]
    public void The_module_both_bundles_carry_imports_nothing_that_could_follow_it_into_the_other_bundle()
    {
        var owned = Path.Combine(_resources, "rask-owned.ts");

        var reached = Reachable(owned).Select(Path.GetFileName).ToList();

        Assert.Equal(["rask-owned.ts"], reached);
        Assert.Contains("__raskHookSeam", File.ReadAllText(owned), StringComparison.Ordinal);
    }

    // The modules rask-hooks.ts imports for their side effects: the hooks most pages need, and nothing else.
    private static List<string> HookModules() =>
        [.. SideEffectImport().Matches(File.ReadAllText(Path.Combine(_resources, "rask-hooks.ts")))
            .Select(match => match.Groups[1].Value + ".ts")];

    private static string FileOf(string script) =>
        Path.Combine(_resources, script.Length == 0 ? "rask-hooks.ts" : Path.Combine("rask-hooks", script + ".ts"));

    // The attributes a script's own modules name: those imported for their side effects, or the file and its lib/ parts.
    private static IEnumerable<string> Named(string script) =>
        (script.Length == 0 ? HookModules().Select(module => Path.Combine(_resources, module)) : ReachableInTheFolder(FileOf(script)).Where(InTheFolder))
        .SelectMany(file => DataRaskName().Matches(File.ReadAllText(file)).Select(match => match.Value))
        .Distinct(StringComparer.Ordinal);

    private static bool InTheFolder(string file) => file.StartsWith(Path.Combine(_resources, "rask-hooks") + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    // HOOKS and PLATFORM, read the way the module writes them: the names without their data-rask-, a line or several each.
    private static Dictionary<string, List<string>> Table()
    {
        var source = CommentToEndOfLine().Replace(File.ReadAllText(Path.Combine(_resources, "rask-hook-table.ts")), string.Empty);
        var table = source[source.IndexOf("export const HOOKS", StringComparison.Ordinal)..];
        table = table[(table.IndexOf("= {", StringComparison.Ordinal) + 3)..table.IndexOf("};", StringComparison.Ordinal)];
        var scripts = ScriptRow().Matches(table).ToDictionary(
            row => row.Groups["name"].Value.Trim('"'),
            row => Words(row.Groups["attributes"].Value).Select(name => "data-rask-" + name).ToList(),
            StringComparer.Ordinal);
        scripts[""].AddRange(Words(source[source.IndexOf("export const PLATFORM", StringComparison.Ordinal)..]));

        Assert.True(scripts.Count > 10 && scripts[""].Count > 25, "HOOKS is no longer written the way this test reads it.");
        return scripts;
    }

    // ALONE, the scripts of rask-hooks/alone/.
    private static IEnumerable<string> Alone()
    {
        var source = File.ReadAllText(Path.Combine(_resources, "rask-hook-table.ts"));
        var alone = source[source.IndexOf("export const ALONE", StringComparison.Ordinal)..];
        return Words(alone[..alone.IndexOf(';', StringComparison.Ordinal)]);
    }

    private static IEnumerable<string> Words(string source) =>
        StringLiteral().Matches(source).SelectMany(match => match.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static HashSet<string> Reachable(string entry) => Reachable(entry, static _ => true);

    // Down to what the folder imports from above it, and no further: that is another script's.
    private static HashSet<string> ReachableInTheFolder(string entry) => Reachable(entry, InTheFolder);

    private static HashSet<string> Reachable(string entry, Func<string, bool> follow)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>([Path.GetFullPath(entry)]);
        while (pending.TryPop(out var file))
        {
            if (!seen.Add(file) || !File.Exists(file) || !follow(file))
            {
                continue;
            }

            foreach (Match import in ImportedModule().Matches(File.ReadAllText(file)))
            {
                var relative = import.Groups[1].Value;
                var module = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, relative[..^".js".Length]));
                pending.Push(module + (File.Exists(module + ".tsx") ? ".tsx" : ".ts"));
            }
        }

        return seen;
    }

    private static string LocateRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Rask.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.NotNull(dir);
        return dir!;
    }

    [GeneratedRegex("data-rask-[a-z]+(?:-[a-z]+)*")]
    private static partial Regex DataRaskName();

    [GeneratedRegex("""^import "\./(rask-[a-z-]+)\.js";""", RegexOptions.Multiline)]
    private static partial Regex SideEffectImport();

    [GeneratedRegex("""(?:from|import)\s+"(\.{1,2}/[^"]+\.js)";""")]
    private static partial Regex ImportedModule();

    [GeneratedRegex("\"([^\"]*)\"")]
    private static partial Regex StringLiteral();

    // One script of HOOKS: its name, quoted or not, and the strings up to the comma that ends them.
    [GeneratedRegex("""^\s*(?<name>"[a-z-]*"|[a-z]+):(?<attributes>[^,]*),""", RegexOptions.Multiline | RegexOptions.ExplicitCapture)]
    private static partial Regex ScriptRow();

    [GeneratedRegex("""(?<=["{, ])"(rask-[a-z-]+)":""")]
    private static partial Regex SharedModule();

    [GeneratedRegex("//[^\n]*")]
    private static partial Regex CommentToEndOfLine();
}
