using System.Text.RegularExpressions;

namespace UiTests;

/// <summary>While the kit it replaces is still served, a page can hold both: neither may set what the other reads.</summary>
public sealed partial class TwoKitsTests
{
    [Fact]
    public void The_two_stylesheets_name_no_variable_and_no_class_in_common()
    {
        var before = Named("src/Rask.Old/Styles/ui.css");
        var now = Named("src/Rask.Ui/Styles/kit.css", "src/Rask.Ui/Styles/generated/theme.css", "src/Rask.Ui/Styles/generated/nova.css", "src/Rask.Ui/Styles/generated/vega.css");

        var shared = before.Intersect(now, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

        Assert.True(before.Count > 20 && now.Count > 200, $"{before.Count} and {now.Count} names were read.");
        Assert.True(shared.Length == 0, "Both kits name " + string.Join(", ", shared));
    }

    private static HashSet<string> Named(params string[] sheets) =>
        [.. sheets.SelectMany(static sheet => Name().Matches(Comment().Replace(File.ReadAllText(Path.Combine(Root(), sheet)), "")).Select(static m => m.Value.TrimEnd(':', ' ')))];

    private static string Root()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "Rask.slnx")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }

        return folder;
    }

    // A variable where it is set, a class where it is styled.
    [GeneratedRegex(@"--[a-z][\w-]*\s*:|\.ui-[a-z][\w-]*")]
    private static partial Regex Name();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comment();
}
