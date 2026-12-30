namespace Rask.Shadcn;

/// <summary>What the parts of tabs share: which one is chosen, and what they call each other.</summary>
internal sealed class TabsScope(string id, string? chosen, OfferedOptions offered)
{
    private string? _first;

    internal static TabsScope? Here => Context.Get<TabsScope>();

    internal bool Vertical { get; init; }

    /// <summary>What the runtime reads: the tab the page chose, behind a turn that moves when the page itself chose another.</summary>
    internal string? Says { get; init; }

    /// <summary>The field a chosen tab is told by, where somebody listens.</summary>
    internal Component? Field { get; init; }

    internal string TabId(string name) => id + "-tab-" + name;

    internal string PanelId(string name) => id + "-panel-" + name;

    internal bool Shows(string name) => string.Equals(chosen ?? _first, name, StringComparison.Ordinal);

    /// <summary>Takes a tab's place in the list: with none chosen, the first that can be pressed is.</summary>
    internal void Offer(string name)
    {
        offered.Offer(name);
        _first ??= name;
    }
}
