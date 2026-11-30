using System.Text;

namespace Rask.UiTests.Cascade;

/// <summary>
///     A class an app writes on a kit component has the last word over the utility the kit writes there by
///     default — decided by the app's ONE compiled sheet, the way a browser decides it.
/// </summary>
/// <remarks>
///     <para>
///         The kit's classes and the app's are utilities in one layer. Where both set the same property with
///         the same weight, the sheet's order picks the winner, and that order is Tailwind's, not the call
///         site's: <c>.Class("ps-10")</c> on a table's first cell did nothing, because <c>first:ps-0</c>
///         outweighed it. A default written <c>[:where(&amp;)]:…</c> weighs nothing, so whatever the app writes
///         wins, wherever it lands in the sheet.
///     </para>
///     <para>
///         Each component is rendered alone with a class, and for every guarded property the kit sets on that
///         element — in light, at rest, outside every media query — a handful of contradicting utilities are
///         put beside it and the cascade is resolved from the compiled sheet. <see cref="Known" /> names the
///         components where the kit still wins; there an app writes Tailwind's <c>!</c> (<c>ps-10!</c>), as
///         Flux's own guide says to. The full findings land in <c>artifacts/kit-class-overrides.txt</c>.
///     </para>
///     <para>
///         The table is listed there on purpose (the owner, 2026-10-28): it writes Flux's own class list, and an app
///         overrides it with <c>!</c>. Its headings and cells are not: their shared look is the kit sheet's, at no
///         weight (2026-11-02).
///     </para>
/// </remarks>
public sealed class AnAppsClassWinsTests
{
    // Per guarded family: each physical longhand, and the utilities an app would contradict it with.
    private static readonly (string Family, string Property, string[] Utilities)[] Guarded =
    [
        ("padding", "padding-top", ["pt-0", "pt-96", "py-0", "p-0"]),
        ("padding", "padding-bottom", ["pb-0", "pb-96", "py-0", "p-0"]),
        ("padding", "padding-left", ["ps-0", "ps-96", "px-0", "p-0"]),
        ("padding", "padding-right", ["pe-0", "pe-96", "px-0", "p-0"]),
        ("margin", "margin-top", ["mt-0", "mt-96", "my-0", "m-0"]),
        ("margin", "margin-bottom", ["mb-0", "mb-96", "my-0", "m-0"]),
        ("margin", "margin-left", ["ms-0", "ms-96", "mx-0", "m-0"]),
        ("margin", "margin-right", ["me-0", "me-96", "mx-0", "m-0"]),
        ("width", "width", ["w-0", "w-96"]),
        ("width", "min-width", ["min-w-0", "min-w-96"]),
        ("width", "max-width", ["max-w-0", "max-w-96"]),
        ("display", "display", ["hidden", "block", "flex", "grid", "inline-flex"]),
        ("text size", "font-size", ["text-xs", "text-9xl"]),
        ("text colour", "color", ["text-black", "text-amber-50", "text-zinc-950"]),
        ("rounded", "border-top-left-radius", ["rounded-none", "rounded-full"]),
        ("rounded", "border-top-right-radius", ["rounded-none", "rounded-full"]),
        ("rounded", "border-bottom-right-radius", ["rounded-none", "rounded-full"]),
        ("rounded", "border-bottom-left-radius", ["rounded-none", "rounded-full"]),
        ("gap", "row-gap", ["gap-y-0", "gap-y-96", "gap-0"]),
        ("gap", "column-gap", ["gap-x-0", "gap-x-96", "gap-0"]),
    ];

    // What a table's parts set beyond those, and an app lays its columns out with.
    private static readonly (string Family, string Property, string[] Utilities)[] TableOnly =
    [
        ("white-space", "white-space", ["whitespace-normal", "whitespace-pre"]),
        ("text alignment", "text-align", ["text-left", "text-center", "text-right", "text-end"]),
        ("table layout", "table-layout", ["table-auto"]),
        ("overflow", "overflow-x", ["overflow-hidden", "overflow-visible", "overflow-x-auto"]),
    ];

    /// <summary>
    ///     Where the kit's default still outweighs or outruns an app's utility, by component: the families an
    ///     app has to write with <c>!</c> there. Remove a family when its default becomes zero-specificity; the
    ///     test fails on an entry that is no longer true, and on a finding that is not here.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> Known = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // A state, not a look: an error with no message is `hidden`, a closed popover `[&:not(:popover-open)]:hidden`.
        // At no weight an app's `flex` or `block` would show an empty error or a closed popover.
        ["UiError"] = "display",
        ["UiPopover"] = "display",

        // The current / selected / checked ink (`aria-[current=page]:`, `data-selected:`, `data-checked:`) outweighs the
        // dark scheme's resting `dark:text-…`, which is how the state keeps its ink in dark. At no weight dark would win
        // it back, so the state stays a state: an app restyles it with the same variant (`data-selected:text-…`).
        // Their resting ink weighs nothing.
        ["UiNavbarItem"] = "text colour",
        ["UiNavlistItem"] = "text colour",
        ["UiSidebarItem"] = "text colour",
        ["UiTab"] = "text colour",
        ["UiToggle"] = "text colour",

        // The table writes Flux's own class list (the owner, 2026-10-28); an app overrides it with `!`.
        ["UiTable"] = "text colour",
        ["UiTableCell"] = "text colour",
    };

    /// <summary>
    ///     The components this guard cannot see: they render nothing alone (a part that reads its parent's
    ///     scope, a control that needs a service), or put the class on no element of that render.
    /// </summary>
    internal static readonly IReadOnlySet<string> Unseen = new HashSet<string>(StringComparer.Ordinal)
    {
        "UiAutocompleteItem", "UiChartArea", "UiChartAxisGrid", "UiChartAxisLine", "UiChartAxisMark", "UiChartAxisTick",
        "UiChartBar", "UiChartCursor", "UiChartGroup", "UiChartLine", "UiChartPie", "UiChartPoint", "UiChartStack", "UiChartSvg",
        "UiChartZeroLine", "UiColorPickerArea", "UiColorPickerDropper", "UiColorPickerSwatches", "UiDatePickerButton", "UiDatePickerInput", "UiDatetimePickerButton", "UiEditorDialogHeading", "UiFormTabs", "UiPagination",
        "UiPillboxInput", "UiPillboxOption", "UiPillboxOptionCreate", "UiPillboxOptionEmpty", "UiPillboxSearch",
        "UiPillboxTrigger", "UiSelectButton", "UiSelectInput", "UiSelectMultiple", "UiSelectOptionCreate", "UiSelectOptionEmpty",
        "UiSelectSearch", "UiToast", "UiToastGroup",
    };

    // A default as the table's cells wrote it before: heavier than any plain utility.
    private const string Weighted = "first:ps-0";

    // Every utility plain and with Tailwind's `!`, which is how an app overrides a table's defaults.
    private static readonly Lazy<CompiledSheet> Sheet = new(() => CompiledSheet.Parse(KitConsumer.Compile(
        KitConsumer.Import,
        string.Join(' ', Guarded.Concat(TableOnly).SelectMany(guard => guard.Utilities)
            .SelectMany(utility => new[] { utility, utility + "!" }).Append(Weighted).Distinct(StringComparer.Ordinal)))));

    [Fact]
    public void An_apps_utility_beats_the_kits_default_on_every_component_but_the_known_ones()
    {
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var report = new StringBuilder();

        foreach (var type in KitRenders.Components())
        {
            var lost = KitRenders.Elements(type).SelectMany(element => Lost(element, Guarded)).Distinct().ToList();
            if (lost.Count > 0)
            {
                found[KitRenders.Name(type)] = string.Join(", ", lost.Select(l => l.Family).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
                report.AppendLine(KitRenders.Name(type));
                lost.ForEach(l => report.Append("  ").Append(l.Family).Append(": ").Append(l.Kit).Append(" beats ").AppendLine(l.App));
            }
        }

        var listed = string.Join('\n', found.Select(pair => $"[\"{pair.Key}\"] = \"{pair.Value}\","));
        var known = string.Join('\n', Known.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"[\"{pair.Key}\"] = \"{pair.Value}\","));
        File.WriteAllText(Path.Combine(Artifacts(), "kit-class-overrides.txt"), listed + "\n\n" + report);

        Assert.True(
            known == listed,
            "Where an app's utility loses to the kit's default has changed. Write the default the app could not override as "
            + "`[:where(&)]:…`, or make Known this list (each rule that won is in artifacts/kit-class-overrides.txt):\n" + listed);
    }

    [Fact]
    public void Every_component_that_takes_a_class_is_seen_carrying_it_but_the_known_ones()
    {
        var unseen = string.Join(", ", KitRenders.Components()
            .Where(type => KitRenders.Elements(type).Count == 0)
            .Select(type => '"' + KitRenders.Name(type) + '"')
            .Distinct(StringComparer.Ordinal));

        var known = string.Join(", ", Unseen.Order(StringComparer.Ordinal).Select(name => '"' + name + '"'));

        Assert.True(known == unseen, "The components rendered alone with a class that show it on no element are now:\n" + unseen);
    }

    // The owner, 2026-10-28: the table writes Flux's own list, and an app that overrides one writes `!`, as Flux's
    // guide says. Its headings and cells did too until 2026-11-02, when their shared look moved into the kit sheet: a
    // cell now writes only what a call site asked for (a strong tone, an alignment), and that is what `!` overrides.
    [Theory]
    [InlineData(typeof(UiTable))]
    [InlineData(typeof(UiTableCell))]
    public void A_table_part_holds_Fluxs_defaults_and_an_apps_class_with_a_bang_beats_them(Type part)
    {
        var elements = KitRenders.Elements(part);

        var held = elements.SelectMany(element => Lost(element, [.. Guarded, .. TableOnly])).Distinct().ToList();
        var lost = elements.SelectMany(element => Lost(element, [.. Guarded, .. TableOnly], bang: true)).Distinct().ToList();

        Assert.NotEmpty(held);
        Assert.Empty(lost);
    }

    // A heading's and a cell's look is the kit sheet's, at no weight, below utilities (owner, 2026-11-02): ps-10 wins as it is.
    [Theory]
    [InlineData(typeof(UiTableColumns))]
    [InlineData(typeof(UiTableRows))]
    [InlineData(typeof(UiTableRow))]
    [InlineData(typeof(UiTableColumn))]
    public void A_table_part_with_no_defaults_of_its_own_yields_to_an_apps_class(Type part)
    {
        var elements = KitRenders.Elements(part);

        var lost = elements.SelectMany(element => Lost(element, [.. Guarded, .. TableOnly])).Distinct().ToList();

        Assert.NotEmpty(elements);
        Assert.Empty(lost);
    }

    // The look every heading and cell shares is the kit sheet's, on their markers, at no weight and below utilities.
    [Theory]
    [InlineData("th", "data-ui-column")]
    [InlineData("td", "data-ui-cell")]
    public void A_plain_heading_and_cell_take_their_look_from_the_sheet_and_yield_it_to_an_apps_class(string tag, string marker)
    {
        var element = new StyledElement(tag, new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal) { [marker] = "" });

        var drawn = new[] { "padding-top", "padding-right", "font-size", "color" }.Select(property => Sheet.Value.Winner(element, property)).ToList();
        var lost = Lost(element, [.. Guarded, .. TableOnly]).ToList();

        Assert.All(drawn, Assert.NotNull);
        Assert.Empty(lost);
    }

    // A row of a list of options is drawn by the kit sheet on its marker too (#1316): ~400 bytes of classes a row, once.
    [Theory]
    [InlineData("data-ui-option")]
    [InlineData("data-ui-listbox-option")]
    public void A_row_of_options_takes_its_look_from_the_sheet_and_yields_it_to_an_apps_class(string marker)
    {
        var element = new StyledElement("div", new HashSet<string>(UiListboxLook.Option.Split(' '), StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal) { [marker] = "", ["role"] = "option" });

        var drawn = new[] { "padding-top", "padding-left", "font-size", "color", "display", "width" }.Select(property => Sheet.Value.Winner(element, property)).ToList();
        var lost = Lost(element, Guarded).ToList();

        Assert.All(drawn, Assert.NotNull);
        Assert.Empty(lost);
    }

    [Fact]
    public void The_resolver_tells_a_default_that_weighs_nothing_from_one_that_outweighs_the_app()
    {
        var weightless = new StyledElement("td", new HashSet<string>(StringComparer.Ordinal) { "[:where(&)]:py-3" }, new Dictionary<string, string>(StringComparer.Ordinal));
        var weighted = new StyledElement("td", new HashSet<string>(StringComparer.Ordinal) { Weighted }, new Dictionary<string, string>(StringComparer.Ordinal));

        var yields = Lost(weightless, Guarded).ToList();
        var holds = Lost(weighted, Guarded).ToList();

        Assert.Empty(yields);
        Assert.Contains(holds, l => l is { Family: "padding", App: "ps-96" });
    }

    // Every (family, kit rule, app utility) where the kit's rule still sets the property with the app's class beside it.
    private static IEnumerable<(string Family, string Kit, string App)> Lost(
        StyledElement element, (string Family, string Property, string[] Utilities)[] guards, bool bang = false)
    {
        foreach (var (family, property, utilities) in guards)
        {
            if (Sheet.Value.Winner(element, property) is not { } kit)
            {
                continue;
            }

            foreach (var utility in utilities.Select(utility => bang ? utility + "!" : utility))
            {
                var app = Sheet.Value.Winner(Only(utility), property);
                Assert.True(app is not null && app.Selector.SubjectClasses().Contains(utility, StringComparer.Ordinal), $"the sheet has no .{utility} that sets {property}.");

                if (app.Declarations[property].Value != kit.Declarations[property].Value && !app.Beats(kit, property))
                {
                    yield return (family, kit.Text, utility);
                }
            }
        }
    }

    private static string Artifacts() => Directory.CreateDirectory(Path.Combine(RepoRoot.FullPath, "artifacts")).FullName;

    private static StyledElement Only(string utility) =>
        new("div", new HashSet<string>(StringComparer.Ordinal) { utility }, new Dictionary<string, string>(StringComparer.Ordinal));
}
