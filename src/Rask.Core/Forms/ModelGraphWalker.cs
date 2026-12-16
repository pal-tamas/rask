using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;

namespace Rask.Core.Forms;

// Reflective traversal of a model graph: a form's or a request's nested objects and collection items, reached without
// per-level opt-in.
//
// Trim safety: the model graph is reflected over at runtime. Consumers must preserve the
// public properties of every reachable model type — typically through
// `[DynamicallyAccessedMembers]` on the binding source or a TrimmerRoot descriptor — for every
// nested type as for the root.
public static class ModelGraphWalker
{
    // Bounds on one walk, which runs on every validation. A model is a form's worth of objects; past these it is an
    // entity graph (an order's customer's every order…), and walking it is a request's worth of work, or a database's.
    internal const int MaxDepth = 32;
    internal const int MaxNodes = 10_000;

    // Breadth-first walk over `root` and everything reachable through its public instance
    // properties / IEnumerable items / IDictionary values. Yields each visited reference at
    // most once (cycle-safe via reference equality). Leaves — primitives, strings, enums,
    // decimals, DateTime/DateOnly/TimeOnly/TimeSpan, Guid, Uri, and their nullable variants —
    // are not yielded and do not propagate the walk; collections themselves *are* yielded,
    // and have nothing of their own to ask.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Walks the user's model graph via reflection. The consumer is responsible for " +
                        "preserving the public properties of every reachable model type — same constraint " +
                        "as for the root model.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "GetProperties on each visited object's runtime type — see IL2026 justification.")]
    public static IEnumerable<object> Walk(object root)
    {
        if (root is null)
        {
            yield break;
        }

        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<(object Node, int Depth)>();
        queue.Enqueue((root, 0));
        visited.Add(root);

        while (queue.TryDequeue(out var next))
        {
            var (current, depth) = next;
            yield return current;

            if (depth >= MaxDepth)
            {
                continue;
            }

            foreach (var child in EnumerateChildren(current))
            {
                if (child is null || IsLeaf(child.GetType()) || IsOpaque(child) || !visited.Add(child))
                {
                    continue;
                }

                if (visited.Count > MaxNodes)
                {
                    ReportCapped(root);
                    yield break;
                }

                queue.Enqueue((child, depth + 1));
            }
        }
    }

    // What is never walked into: a query (enumerating it runs it — a DbSet, an IQueryable navigation), reflection's
    // own objects (a Type's properties reach every assembly loaded), a delegate, a stream, a task, and EF's lazy loader
    // (it leads to the DbContext).
    private static bool IsOpaque(object value) =>
        value is IQueryable or MemberInfo or Assembly or Delegate or Stream or Task
        || UnloadedNavigation.IsLoader(value.GetType());

    private static void ReportCapped(object root) =>
        Diagnostics.RaskDiagnostics.ReportOnce(
            "modelgraph:capped:" + root.GetType().FullName,
            Diagnostics.RaskLogLevel.Warning,
            "Rask.Forms",
            () => $"Validating a {root.GetType().Name} reached more than {MaxNodes} objects, so the objects past those "
                  + "were not validated. A form's model is what the form edits: give it its own type rather than an "
                  + "entity whose navigations reach the rest of the database.");

    // Resolves a property path (e.g. "Address.Street", "Items[0].Name",
    // "Settings[\"smtp\"].Host") against `root`. Returns (owner, terminalPropertyName) when the
    // path lands on a property access. Returns null when:
    //   - the path is empty / null,
    //   - the terminal segment is an indexer with no trailing property (e.g. "Items[0]"),
    //   - any intermediate step can't be followed (missing property, out-of-range, null hop).
    public static (object Owner, string Property)? Resolve(object root, string path) => Resolve(root, path, ignoreCase: false);

    // The same, a member's name matched case aside when asked: an entry's refusal names its parameter (`amount`) or the
    // property it sets (`Amount`), and the request member it lands under is the second. Answers the member's own name.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reflects over the user's model graph — see Walk for the trim-safety contract.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "GetProperty on the resolved owner's runtime type — see Walk.")]
    internal static (object Owner, string Property)? Resolve(object root, string path, bool ignoreCase)
    {
        if (root is null || string.IsNullOrEmpty(path))
        {
            return null;
        }

        var segments = SplitPath(path);
        if (segments.Count == 0)
        {
            return null;
        }

        var current = root;
        for (var i = 0; i < segments.Count - 1; i++)
        {
            if (current is null)
            {
                return null;
            }

            current = StepInto(current, segments[i], ignoreCase);
        }

        var last = segments[^1];
        if (last.IsIndexed || current is null)
        {
            return null;
        }

        var prop = Member(current, last.Name, ignoreCase);
        return prop is null ? null : (current, prop.Name);
    }

    // A plain form's component answers with its own members, any accessibility, case aside: a refusal names the entry's parameter.
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "GetProperty on the resolved owner's runtime type — see Walk.")]
    private static PropertyInfo? Member(object current, string name, bool ignoreCase) =>
        current is Component component
            ? ComponentMembers.Find(component, name)
            : current.GetType().GetProperty(name, Members(ignoreCase));

    private static BindingFlags Members(bool ignoreCase) =>
        ignoreCase ? BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase : BindingFlags.Instance | BindingFlags.Public;

    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "GetProperties on the runtime type of the instance — see Walk.")]
    private static IEnumerable<object?> EnumerateChildren(object instance)
    {
        // Dictionaries: walk values, skip keys (typically primitives; validators rarely
        // target dictionary keys directly).
        if (instance is IDictionary dict)
        {
            foreach (var v in dict.Values)
            {
                yield return v;
            }

            yield break;
        }

        // A query is not its rows until it runs, and walking it would run it.
        if (instance is IQueryable)
        {
            yield break;
        }

        // Plain collections: yield items. Strings implement IEnumerable but we treat them
        // as leaves (IsLeaf handles it before enqueue, but check here too so we don't
        // enumerate their characters).
        if (instance is IEnumerable seq and not string)
        {
            foreach (var item in seq)
            {
                yield return item;
            }

            yield break;
        }

        // A plain form's component: the rows and models it holds, never its props, services or children.
        if (instance is Component component)
        {
            foreach (var held in ComponentMembers.Children(component))
            {
                yield return held;
            }

            yield break;
        }

        var type = instance.GetType();
        foreach (var prop in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            // A leaf leads nowhere, so it is not read at all; nor is an EF navigation that is not loaded (reading it
            // would load it — UnloadedNavigation).
            if (prop.GetIndexParameters().Length > 0
                || !prop.CanRead
                || IsLeaf(prop.PropertyType)
                || UnloadedNavigation.Is(instance, prop))
            {
                continue;
            }

            object? value;
            try
            {
                value = prop.GetValue(instance);
            }
            catch
            {
                continue;
            }

            yield return value;
        }
    }

    internal static bool IsLeaf(Type type)
    {
        if (type.IsPrimitive)
        {
            return true;
        }

        if (type.IsEnum)
        {
            return true;
        }

        if (type == typeof(string)
            || type == typeof(decimal)
            || type == typeof(DateTime)
            || type == typeof(DateTimeOffset)
            || type == typeof(DateOnly)
            || type == typeof(TimeOnly)
            || type == typeof(TimeSpan)
            || type == typeof(Guid)
            || type == typeof(Uri))
        {
            return true;
        }

        var underlying = Nullable.GetUnderlyingType(type);
        return underlying is not null && IsLeaf(underlying);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "GetProperty on the runtime type of the current node — see Walk.")]
    private static object? StepInto(object current, PathSegment seg, bool ignoreCase)
    {
        // `Start.Quantity` over a value object a control binds a member of: the member of its draft.
        if (!seg.IsIndexed && ValueDrafts.Find(current, seg.Name) is { } draft)
        {
            return draft;
        }

        var prop = Member(current, seg.Name, ignoreCase);
        if (prop is null)
        {
            return null;
        }

        object? value;
        try
        {
            value = prop.GetValue(current);
        }
        catch
        {
            return null;
        }

        if (!seg.IsIndexed || value is null)
        {
            return value;
        }

        var key = seg.Index!;
        if (value is Array arr)
        {
            return TryParseIndex(key, out var idx) && idx >= 0 && idx < arr.Length
                ? arr.GetValue(idx)
                : null;
        }

        if (value is IList list)
        {
            return TryParseIndex(key, out var idx) && idx >= 0 && idx < list.Count
                ? list[idx]
                : null;
        }

        if (value is IDictionary dict)
        {
            if (dict.Contains(key))
            {
                return dict[key];
            }

            return TryParseIndex(key, out var i) && dict.Contains(i) ? dict[i] : null;
        }

        return null;
    }

    // A collection index inside a field path ("Items[10].Name") is structure, not a user-facing number:
    // it is produced by the framework and round-trips through the wire, so it parses invariantly no
    // matter what culture the render or dispatch is running under.
    private static bool TryParseIndex(string key, out int index) =>
        int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out index);

    internal static List<PathSegment> SplitPath(string path)
    {
        var segments = new List<PathSegment>();
        var i = 0;
        while (i < path.Length)
        {
            if (path[i] == '.')
            {
                i++;
                continue;
            }

            var start = i;
            while (i < path.Length && path[i] != '.' && path[i] != '[')
            {
                i++;
            }

            var name = path.Substring(start, i - start);
            if (name.Length == 0)
            {
                return new List<PathSegment>();
            }

            string? index = null;
            if (i < path.Length && path[i] == '[')
            {
                var close = path.IndexOf(']', i + 1);
                if (close < 0)
                {
                    return new List<PathSegment>();
                }

                index = path.Substring(i + 1, close - i - 1);
                if (index.Length >= 2 && index[0] == '"' && index[^1] == '"')
                {
                    index = index.Substring(1, index.Length - 2);
                }

                i = close + 1;
            }

            segments.Add(new PathSegment(name, index));
        }

        return segments;
    }

    internal readonly record struct PathSegment(string Name, string? Index)
    {
        public bool IsIndexed => Index is not null;
    }
}
