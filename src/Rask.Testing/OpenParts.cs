namespace Rask.Testing;

/// <summary>
///     What of a page a reader sees: its markup says what the page itself opened, and this keeps what the browser opened or closed by itself
///     since, as a press on a dialog's trigger does with no word to the page.
/// </summary>
/// <remarks>
///     A window, a menu or a folded part stands in the markup while it is closed, so markup alone doesn't say what is seen. The page's next
///     word on a part goes before the browser's, as it does in the runtime.
/// </remarks>
internal sealed class OpenParts
{
    // Whether it is open, and what the page said of it when the browser moved it.
    private readonly Dictionary<string, (bool IsOpen, string? Said)> _moved = new(StringComparer.Ordinal);

    /// <summary>Whether what is closed counts as seen: for this repository's tests of the markup a component writes, never for an app's.</summary>
    internal bool SeesClosed { get; set; }

    /// <summary>The closed part <paramref name="node" /> stands in or is, null when a reader sees it.</summary>
    internal HtmlNode? ClosedAround(HtmlNode node)
    {
        if (SeesClosed)
        {
            return null;
        }

        HtmlNode? closed = null;
        HtmlNode? inner = null;
        for (var at = node; at is not null; inner = at, at = at.Parent)
        {
            if (!Shows(at, inner))
            {
                closed = at;
            }
        }

        return closed;
    }

    /// <summary>What a reader sees of <paramref name="root" />, in document order; nothing when it stands in a closed part itself.</summary>
    internal IEnumerable<HtmlNode> Seen(HtmlNode root) => ClosedAround(root) is null ? Within(root) : [];

    private IEnumerable<HtmlNode> Within(HtmlNode node)
    {
        yield return node;
        foreach (var seen in node.Children.Where(child => SeesClosed || (Shows(node, child) && Shows(child, null))).SelectMany(Within))
        {
            yield return seen;
        }
    }

    // Whether `node` shows itself and, of a folded <details>, the child asked for.
    private bool Shows(HtmlNode node, HtmlNode? child) => node.Tag is "details"
        ? !node.Attributes.ContainsKey("hidden") && (child is null || IsSummaryOf(node, child) || IsOpen(node))
        : IsOpen(node);

    private static bool IsSummaryOf(HtmlNode details, HtmlNode child) =>
        ReferenceEquals(details.Children.FirstOrDefault(static c => c.Tag is "summary"), child);

    internal bool IsOpen(HtmlNode node)
    {
        if (!Opens(node))
        {
            return true;
        }

        return _moved.Count > 0 && _moved.TryGetValue(Key(node), out var moved) ? moved.IsOpen : Said(node) is "open";
    }

    // Whether it is one of the parts that open and close. The toasts' corner and a sidebar are popovers only for the top layer: they are seen as they stand.
    private bool Opens(HtmlNode node) => node.Tag is "dialog" or "details" || node.Attributes.ContainsKey("hidden") || IsPopover(node)
        || (_moved.Count > 0 && node.Id is { Length: > 0 } id && _moved.ContainsKey("#" + id));

    private static bool IsPopover(HtmlNode node) =>
        node.Attributes.ContainsKey("popover") && !node.Attributes.ContainsKey("data-rask-toaster") && !node.Attributes.ContainsKey("data-sidebar-name");

    // What the page says of it, "open" or "closed"; null where it says nothing and the browser alone knows, which has it closed at first.
    private static string? Said(HtmlNode node) => node switch
    {
        _ when node.Attributes.ContainsKey("hidden") => "closed",
        { Tag: "dialog" } when node.Attribute("data-rask-modal-open") is { } word => Word(word is "true"),
        { Tag: "dialog" or "details" } => node.Attributes.ContainsKey("open") ? "open" : null,
        _ when IsPopover(node) => node.Attribute("data-rask-popover-open") is { } word ? Word(word is "true") : null,
        _ => "open",
    };

    private static string Word(bool isOpen) => isOpen ? "open" : "closed";

    // An id names it across renders; what has none is known by where it stands.
    private static string Key(HtmlNode node)
    {
        if (node.Id is { Length: > 0 } id)
        {
            return "#" + id;
        }

        var steps = new List<string>();
        for (var at = node; at.Parent is { } parent; at = parent)
        {
            if (at.Id is { Length: > 0 } around)
            {
                steps.Add("#" + around);
                break;
            }

            steps.Add(parent.Children.TakeWhile(child => !ReferenceEquals(child, at)).Count().ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return string.Join('/', steps);
    }

    /// <summary>The open window <paramref name="node" /> waits behind, null when a reader can use it: what stands in any open window, one behind another too, is let through.</summary>
    internal HtmlNode? WindowBefore(HtmlNode root, HtmlNode node)
    {
        if (SeesClosed)
        {
            return null;
        }

        var open = Seen(root).Where(at => at.Tag is "dialog" && (at.Attributes.ContainsKey("data-rask-modal") || (_moved.Count > 0 && _moved.ContainsKey(Key(at))))).ToList();
        return Around(node).Any(at => open.Contains(at) || at.Attributes.ContainsKey("data-rask-toaster")) ? null : open.LastOrDefault();
    }

    /// <summary>A part the browser has moved: what the page is told of it.</summary>
    internal sealed record Move(string Part, bool Opened, string? Field = null, string? FieldSays = null);

    internal static HtmlNode? At(HtmlNode root, string key) => root.DescendantsAndSelf().FirstOrDefault(node => string.Equals(Key(node), key, StringComparison.Ordinal));

    /// <summary>The page was drawn: where it says another thing of a part than when the browser moved it, or no longer has it, its word counts again.</summary>
    internal void Drawn(Func<HtmlNode> root)
    {
        if (_moved.Count == 0)
        {
            return;
        }

        var drawn = root();
        foreach (var (key, moved) in _moved.ToList())
        {
            if (At(drawn, key) is not { } node || !string.Equals(Said(node), moved.Said, StringComparison.Ordinal))
            {
                _moved.Remove(key);
            }
        }
    }

    /// <summary>The page is another one: what the browser had open over the last is gone.</summary>
    internal void Navigated(HtmlNode root)
    {
        foreach (var key in _moved.Keys.Where(key => At(root, key) is not { } node || IsPopover(node) || node.Tag is "dialog").ToList())
        {
            _moved.Remove(key);
        }
    }

    /// <summary>Does what a browser does by itself as <paramref name="pressed" /> is pressed. <c>Acts</c>: the press is a button's that opens or closes something, and not only one beside an open menu.</summary>
    internal (List<Move> Moves, bool Acts) Press(HtmlNode root, HtmlNode pressed)
    {
        var moves = new List<Move>();
        var button = Around(pressed).FirstOrDefault(static node => node.Attributes.ContainsKey("commandfor") || node.Attributes.ContainsKey("popovertarget")
            || node.Tag is "summary" || node.Attributes.ContainsKey("data-rask-discloses") || node.Attributes.ContainsKey("data-rask-tab"));
        var target = button is null ? null : ById(root, button.Attribute("commandfor") ?? button.Attribute("popovertarget"));

        var list = button is null ? ListPressed(pressed) : null;
        Dismiss(root, pressed, target ?? list, moves);
        if (button is null)
        {
            if (list is not null)
            {
                Set(list, true, moves);
            }

            return (moves, list is not null);
        }

        if (target is not null)
        {
            var isOpen = IsOpen(target);
            Set(target, (button.Attribute("command") ?? button.Attribute("popovertargetaction")) switch
            {
                "show-modal" or "show-popover" or "show" => true,
                "close" or "request-close" or "hide-popover" or "hide" => false,
                null or "toggle" or "toggle-popover" => !isOpen,
                _ => isOpen,
            }, moves);
        }
        else if (button.Tag is "summary" && button.Parent is { Tag: "details" } details)
        {
            Fold(root, details, moves);
        }
        else if (button.Attributes.ContainsKey("data-rask-discloses") && ById(root, button.Attribute("aria-controls")) is { } part)
        {
            Set(part, !IsOpen(part), moves);
            Tell(Around(button).FirstOrDefault(static node => node.Attributes.ContainsKey("data-rask-disclosure")), Word(IsOpen(part)), moves);
        }
        else if (button.Attribute("data-rask-tab") is { } tab && Around(button).FirstOrDefault(static node => node.Attribute("role") is "tablist") is { } row)
        {
            Choose(root, row, button, moves);
            Tell(row, tab, moves);
        }

        return (moves, true);
    }

    // A press outside an open popover closes it, and one on a menu's row the menu it stands in. Its own button's press is the button's to answer.
    private void Dismiss(HtmlNode root, HtmlNode pressed, HtmlNode? target, List<Move> moves)
    {
        var isMenuRow = (pressed.Attribute("role") is "menuitem" && !pressed.Attributes.ContainsKey("popovertarget")) || IsTheOneAnswer(pressed);
        foreach (var popover in root.DescendantsAndSelf().Where(node => node.Attribute("popover") is "auto" or "" or "popover" && IsPopover(node) && IsOpen(node)))
        {
            if (!ReferenceEquals(popover, target) && (isMenuRow || !Around(pressed).Contains(popover)))
            {
                Set(popover, false, moves);
            }
        }
    }

    // A row of a list that takes one answer shuts it; one that takes several stays open for the next.
    private static bool IsTheOneAnswer(HtmlNode pressed) => pressed.Attribute("role") is "option"
        && Around(pressed).FirstOrDefault(static node => node.Attributes.ContainsKey("data-rask-list")) is { } list
        && !list.Attribute("data-rask-list")!.Split(' ').Contains("multiple", StringComparer.Ordinal);

    // Details of one name are an accordion: one open at a time.
    private void Fold(HtmlNode root, HtmlNode details, List<Move> moves)
    {
        if (!IsOpen(details) && details.Attribute("name") is { Length: > 0 } name)
        {
            foreach (var other in root.DescendantsAndSelf().Where(node => node.Tag is "details" && Is(node, "name", name)))
            {
                Set(other, false, moves);
            }
        }

        Set(details, !IsOpen(details), moves);
    }

    private void Choose(HtmlNode root, HtmlNode row, HtmlNode chosen, List<Move> moves)
    {
        foreach (var tab in row.DescendantsAndSelf().Where(static node => node.Attributes.ContainsKey("data-rask-tab")))
        {
            if (ById(root, tab.Attribute("aria-controls")) is { } panel)
            {
                Set(panel, ReferenceEquals(tab, chosen), moves);
            }
        }
    }

    // A press on a picker's field, or on the box its chips stand in, opens its list, as the runtime does (rask-hooks/list.ts): none of a part of it
    // with a press of its own, a chip's cross.
    private static HtmlNode? ListPressed(HtmlNode pressed)
    {
        var within = Around(pressed).TakeWhile(static node => !node.Attributes.ContainsKey("data-rask-list")).ToList();
        var root = within.Count == 0 ? pressed : within[^1].Parent;
        var trigger = within.FindIndex(static node => node.Attribute("aria-haspopup") is "listbox");
        return root is null || trigger < 0
               || within.Take(trigger).Any(static node => node.Attributes.ContainsKey("data-rask-on-click") || node.Attributes.ContainsKey("data-rask-list-remove"))
            ? null
            : root.DescendantsAndSelf().FirstOrDefault(IsPopover);
    }

    /// <summary>Whether <paramref name="field" /> is the field of a list: typing in it narrows the list, in the browser where the page doesn't hear it.</summary>
    internal static bool IsListField(HtmlNode field) => field.Attribute("role") is "combobox" && Around(field).Any(static node => node.Attributes.ContainsKey("data-rask-list"));

    /// <summary>Typed into: a field that names its list opens it.</summary>
    internal void Typed(HtmlNode root, HtmlNode field)
    {
        if (field.Attribute("role") is "combobox" && ById(root, field.Attribute("aria-controls")) is { } list
            && Around(list).FirstOrDefault(IsPopover) is { } popup && !IsOpen(popup))
        {
            Set(popup, true, []);
        }
    }

    private void Set(HtmlNode part, bool isOpen, List<Move> moves)
    {
        if (IsOpen(part) == isOpen)
        {
            return;
        }

        var key = Key(part);
        _moved[key] = (isOpen, Said(part));
        moves.Add(new Move(key, isOpen));
    }

    // The part whose first child is the hidden field the runtime writes the reader's choice into, where the page listens.
    private static void Tell(HtmlNode? holder, string word, List<Move> moves)
    {
        if (holder?.Children is [{ Tag: "input" } field, ..] && field.Attribute("type") is "hidden")
        {
            moves.Add(new Move(Key(holder), true, Key(field), word));
        }
    }

    private static HtmlNode? ById(HtmlNode root, string? id) =>
        string.IsNullOrEmpty(id) ? null : root.DescendantsAndSelf().FirstOrDefault(node => string.Equals(node.Id, id, StringComparison.Ordinal));

    internal static IEnumerable<HtmlNode> Around(HtmlNode node)
    {
        for (var at = node; at is not null; at = at.Parent)
        {
            yield return at;
        }
    }

    /// <summary>In words: what <paramref name="closed" /> is, and what a reader presses to open it.</summary>
    internal static string Describe(HtmlNode root, HtmlNode closed, Func<HtmlNode, string> named)
    {
        var kind = closed switch
        {
            { Tag: "dialog" } => "a closed dialog",
            { Tag: "details" } => "a closed <details>",
            _ when IsPopover(closed) => "a closed popover",
            _ => "a hidden part of the page",
        };
        var opener = closed.Tag is "details" ? closed.Children.FirstOrDefault(static child => child.Tag is "summary") : Opener(root, closed);
        return opener is null ? kind : $"{kind}, which {named(opener)} opens";
    }

    private static HtmlNode? Opener(HtmlNode root, HtmlNode closed) => closed.Id is not { Length: > 0 } id
        ? null
        : root.DescendantsAndSelf().FirstOrDefault(node => (node.Tag is "button" || node.Attribute("role") is "button" or "tab")
            && !Around(node).Contains(closed)
            && (Is(node, "commandfor", id) || Is(node, "popovertarget", id) || Is(node, "aria-controls", id)));

    private static bool Is(HtmlNode node, string attribute, string value) => string.Equals(node.Attribute(attribute), value, StringComparison.Ordinal);
}
