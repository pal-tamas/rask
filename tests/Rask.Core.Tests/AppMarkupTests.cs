using System.Reflection;
using Rask.Core.Tests.AppMarkupParts;

namespace Rask.Core.Tests;

using static Rask.Core.Tests.Markup;

// How code that is NOT a component writes markup: `using static <Root>.Markup;`, the class Rask generates into
// every project's root namespace. It carries the framework's tags, the project's own components and every
// referenced component library's, so a test, a fixture or a static helper names them exactly as a component does.
// The import sits BELOW the namespace line: C# reads a namespace's members before its usings, so up at the top a
// component type would win the name (CS0119).

// A base that belongs to someone else: xUnit's TheoryData<…> cannot be given up, and a data source that builds the
// components its theory asserts on is exactly the code that wants the markup.
public class AppMarkupChips : TheoryData<Func<Component>, string>
{
    public AppMarkupChips()
    {
        Add(() => Div.Class("wrap")[Em["new"]], "<div class=\"wrap\"><em>new</em></div>");
        Add(() => Ul[Li["a"], Li["b"]], "<ul><li>a</li><li>b</li></ul>");
        Add(() => AppMarkupChip.Text("own"), "<em>own</em>");
    }
}

// A static class, which can derive from nothing, and a member named after a tag (<map>): the member is the
// class's own and wins the name over the imported entry.
public static class AppMarkupRegistry
{
    private static readonly Dictionary<string, Func<Component>> Map = new(StringComparer.Ordinal)
    {
        ["badge"] = () => Div.Class("wrap")[AppMarkupChip.Text("new")],
        ["title"] = () => H1["Demos"],
    };

    public static Component Build(string key) => Map[key]();

    public static IEnumerable<string> Keys => Map.Keys;
}

public class AppMarkupTests
{
    [Theory]
    [ClassData(typeof(AppMarkupChips))]
    public void A_class_whose_base_is_not_ours_names_markup(Func<Component> build, string expected)
    {
        var component = build();

        var html = component.ToHtml();

        Assert.Equal(expected, html);
    }

    [Fact]
    public void A_static_class_names_tags_and_its_own_assemblys_components()
    {
        var badge = AppMarkupRegistry.Build("badge");
        var title = AppMarkupRegistry.Build("title");

        var html = (badge.ToHtml(), title.ToHtml());

        Assert.Equal(("<div class=\"wrap\"><em>new</em></div>", "<h1>Demos</h1>"), html);
    }

    [Fact]
    public void A_member_named_after_a_tag_keeps_the_name()
    {
        var registry = AppMarkupRegistry.Keys;

        var keys = registry.ToArray();

        Assert.Equal(["badge", "title"], keys);
    }

    [Fact]
    public void A_component_of_the_files_own_namespace_is_reached_through_markup()
    {
        var chip = Markup.SameNamespaceChip;

        var html = chip.ToHtml();

        Assert.Equal("<b>here</b>", html);
    }

    [Fact]
    public void The_type_stays_nameable_beside_its_entry()
    {
        var entry = AppMarkupChip;

        var type = typeof(AppMarkupChip);

        Assert.IsType(type, entry);
    }

    [Fact]
    public void The_generated_class_is_internal_and_static()
    {
        var markup = typeof(AppMarkupTests).Assembly.GetType("Rask.Core.Tests.Markup", throwOnError: true)!;

        var shape = (markup.IsPublic, markup.IsAbstract && markup.IsSealed);

        Assert.Equal((false, true), shape);
    }

    [Fact]
    public void An_own_component_named_after_a_tag_keeps_the_bare_name()
    {
        var property = typeof(AppMarkupTests).Assembly.GetType("Rask.Core.Tests.Markup", throwOnError: true)!
            .GetProperty("Kbd", BindingFlags.NonPublic | BindingFlags.Static)!;

        var built = property.PropertyType;

        Assert.Equal(typeof(Kbd), built);
    }
}

internal sealed partial class SameNamespaceChip : Component
{
    protected override Component? Render() => B["here"];
}
