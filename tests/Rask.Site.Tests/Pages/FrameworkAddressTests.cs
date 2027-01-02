using System.Text.RegularExpressions;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Rask.Site.Features;

namespace Rask.Site.Tests.Pages;

/// <summary>
///     Every page of the documentation the framework itself names is there: in a message, a problem's <c>type</c>, a build error,
///     a diagnostic's help link, a comment an IDE shows, a package's readme.
/// </summary>
/// <remarks>
///     Read from the sources, where an address is written whole or as <c>DocsSite.Guides</c> and the rest of it. Nobody who writes
///     such a message sees the page it points to, and whoever reads it is already in trouble.
/// </remarks>
public sealed partial class FrameworkAddressTests
{
    private const string Docs = "https://rask.sh/docs/";

    [Fact]
    public void Every_address_the_framework_names_is_a_page_and_a_section_of_the_site()
    {
        var addresses = Sources().SelectMany(static source => Addresses(source.Text).Select(address => (source.File, Address: address))).ToList();

        // One of each way to write it: a pattern that stopped matching would find nothing wrong.
        Assert.Contains(addresses, static a => a is { File: "src/Rask.Server/App/RaskApiValidation.cs", Address: "validation/#a-rejected-request" });
        Assert.Contains(addresses, static a => a is { File: "src/Rask.Core/Forms/OfferedOptions.cs", Address: "form-binding/#what-a-choice-takes" });
        Assert.Contains(addresses, static a => a is { File: "src/Rask.Wasm/build/Rask.Wasm.targets", Address: "localization/" });

        var wrong = addresses.Where(static a => !IsThere(a.Address)).Select(static a => $"{a.File}: {Docs}{a.Address}").Distinct(StringComparer.Ordinal).ToList();

        Assert.True(wrong.Count == 0, "These addresses name no page, or no section of it (a page's address ends with a slash):\n  " + string.Join("\n  ", wrong));
    }

    [Fact]
    public void Every_diagnostic_id_has_its_section_on_the_diagnostics_page()
    {
        // DiagnosticHelp.Link puts the id behind the page's address, so no source spells these addresses.
        var ids = Sources().SelectMany(static source => DiagnosticId().Matches(source.Text)).Select(static match => match.Groups["id"].Value.ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);

        var missing = ids.Except(Sections("diagnostics")).Order(StringComparer.Ordinal).ToList();

        Assert.True(ids.Count > 100, $"Only {ids.Count} diagnostic ids were found in the sources.");
        Assert.Empty(missing);
    }

    [Fact]
    public void No_message_names_a_file_of_the_repository_for_a_page()
    {
        var wrong = Sources().SelectMany(static source => source.Text.Split('\n')
                .Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal) && RepositoryFile().IsMatch(line))
                .Select(line => $"{source.File}: {line.Trim()}"))
            .ToList();

        Assert.True(wrong.Count == 0, "Whoever reads these has no checkout of Rask. Name the page: DocsSite.Guides + \"forms/#rules\".\n  " + string.Join("\n  ", wrong));
    }

    private static bool IsThere(string address)
    {
        if (address is "" or "components/")
        {
            return true;
        }

        if (Component().Match(address) is { Success: true } component)
        {
            return Kit.KitPages.All.FirstOrDefault(page => string.Equals(page.Address, component.Groups["name"].Value, StringComparison.Ordinal)) is { } kit
                && (!component.Groups["section"].Success || kit.Headings.Any(heading => string.Equals(heading.Id, component.Groups["section"].Value, StringComparison.Ordinal)));
        }

        return Page().Match(address) is { Success: true } page
            && GuideCatalog.Find(page.Groups["slug"].Value) is { } guide
            && (!page.Groups["section"].Success || Sections(guide.Slug).Contains(page.Groups["section"].Value));
    }

    // As DocsLinkTests: the ids the page is drawn with.
    private static HashSet<string> Sections(string slug) =>
        Markdig.Markdown.Parse(GuideCatalog.ReadMarkdown(slug)!, Markdown.Pipeline).Descendants<HeadingBlock>()
            .Select(static heading => heading.GetAttributes().Id).OfType<string>().ToHashSet(StringComparer.Ordinal);

    private static IEnumerable<string> Addresses(string text) =>
        Written().Matches(text).Select(static match => match.Groups["rest"].Value.TrimEnd('.'))
            .Concat(FromConstant().Matches(text).Select(static match => match.Groups["rest"].Value.TrimEnd('.')))
            // The id behind it is the next test's.
            .Where(static address => address != "diagnostics/#");

    // What ships: the packages' code, their build files and readmes, and what `rask new` writes. Not the site, whose own links are the other tests'.
    private static IEnumerable<(string File, string Text)> Sources()
    {
        var root = Root();
        return Directory.EnumerateDirectories(Path.Combine(root, "src")).Where(static folder => Path.GetFileName(folder) != "Rask.Site")
            .SelectMany(Files).Append(Path.Combine(root, "NUGET.md"))
            .Select(file => (File: Path.GetRelativePath(root, file).Replace('\\', '/'), Text: File.ReadAllText(file)))
            .Where(static source => source.Text.Contains("docs/", StringComparison.Ordinal) || source.Text.Contains("DocsSite", StringComparison.Ordinal)
                || source.Text.Contains("\"RASK", StringComparison.Ordinal))
            .ToList();
    }

    private static IEnumerable<string> Files(string folder) =>
        Path.GetFileName(folder) is "bin" or "obj" or "node_modules" or "wwwroot"
            ? []
            : Directory.EnumerateFiles(folder).Where(static file => Path.GetExtension(file) is ".cs" or ".targets" or ".props" or ".md" or ".editorconfig" or "")
                .Concat(Directory.EnumerateDirectories(folder).SelectMany(Files));

    private static string Root()
    {
        for (var folder = AppContext.BaseDirectory; folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (File.Exists(Path.Combine(folder, "Rask.slnx")))
            {
                return folder;
            }
        }

        throw new InvalidOperationException("No Rask.slnx above the tests.");
    }

    [GeneratedRegex("""https://rask\.sh/docs/(?<rest>[^\s"'<>()\[\]\\{},;]*)""")]
    private static partial Regex Written();

    [GeneratedRegex("""(DocsSite\.Guides\s*\+\s*"|\{DocsSite\.Guides\})(?<rest>[^\s"<>()\\{},;]*)""")]
    private static partial Regex FromConstant();

    [GeneratedRegex("""^components/(?<name>[a-z0-9-]+)/(#(?<section>.+))?$""")]
    private static partial Regex Component();

    [GeneratedRegex("""^(?<slug>[a-z0-9-]+)/(#(?<section>.+))?$""")]
    private static partial Regex Page();

    [GeneratedRegex("\"(?<id>RASK\\d{3})\"")]
    private static partial Regex DiagnosticId();

    [GeneratedRegex("""["(' ]docs/[a-z0-9-]+\.md|pal-tamas/rask/blob/main/docs/""")]
    private static partial Regex RepositoryFile();
}
