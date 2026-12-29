using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Generators;

// RASK371: the app's own classes registered for its pages and components asking for each other in their constructors.
// The container could only say so when a page is first built (or, in Development, as the host starts); the generator
// sees the whole constructor graph, so it says so at build time and names every class in the cycle. An edge out of a
// class the app registers itself is not followed (its registration may build it any way it likes), and an interface is
// never an edge — either breaks a cycle.
public sealed partial class ComponentFactoryGenerator
{
    /// <summary>RASK371: The app's own classes ask for each other.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class Cart(Checkout checkout) { }   // RASK371
    ///
    /// public sealed class Checkout(Cart cart) { }
    ///
    /// public sealed partial class CartPage(Cart cart) : Component
    /// {
    ///     protected override Component? Render() => P["Cart"];
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class Cart { }
    ///
    /// public sealed class Checkout
    /// {
    ///     public void Pay(Cart cart) { }
    /// }
    ///
    /// public sealed partial class CartPage(Cart cart) : Component
    /// {
    ///     protected override Component? Render() => P["Cart"];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask371 = new(
        "RASK371",
        "The app's own classes ask for each other",
        "'{0}' cannot be built: its constructor's classes ask for each other ({1}) — take one of them as a method "
        + "argument instead, or ask for an interface registered in Program.cs",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "Rask registers the app's own classes a page or a component asks for in its constructor, and what "
                     + "those ask for in turn. When they ask for each other, none of them can be built: the container "
                     + "would report the cycle only when the page is first opened. Each cycle is reported once, at the "
                     + "first of its classes by name.",
        helpLinkUri: DiagnosticHelp.Link("RASK371"));

    private static void ReportCycles(SourceProductionContext spc, IReadOnlyList<ServiceNode> nodes, ISet<string> registered)
    {
        var graph = new Dictionary<string, ServiceNode>(StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            graph[node.Fqn] = node;
        }

        foreach (var cycle in Cycles(graph, registered))
        {
            var first = graph[cycle[0]];
            spc.ReportDiagnostic(Diagnostic.Create(Rask371, first.Location?.ToLocation() ?? Location.None,
                first.Name, string.Join(" -> ", cycle.Concat(new[] { cycle[0] }).Select(f => graph[f].Name))));
        }
    }

    // One cycle per strongly connected component that has one, each starting at its first class by name.
    private static IEnumerable<List<string>> Cycles(Dictionary<string, ServiceNode> graph, ISet<string> registered)
    {
        IEnumerable<string> Next(string fqn) =>
            registered.Contains(fqn)
                ? Enumerable.Empty<string>()
                : graph[fqn].Dependencies.Where(d => graph.ContainsKey(d) && !registered.Contains(d));

        foreach (var component in Components(graph.Keys, Next))
        {
            var start = component.OrderBy(static c => c, StringComparer.Ordinal).First();
            if (component.Count == 1 && !Next(start).Contains(start, StringComparer.Ordinal))
            {
                continue;
            }

            yield return PathBack(start, new HashSet<string>(component, StringComparer.Ordinal), Next);
        }
    }

    // Tarjan's strongly connected components, visited in name order so the report is stable.
    private static List<List<string>> Components(IEnumerable<string> vertices, Func<string, IEnumerable<string>> next)
    {
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        var low = new Dictionary<string, int>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        var onStack = new HashSet<string>(StringComparer.Ordinal);
        var components = new List<List<string>>();

        void Connect(string v)
        {
            index[v] = low[v] = index.Count;
            stack.Push(v);
            onStack.Add(v);
            foreach (var w in next(v))
            {
                if (!index.TryGetValue(w, out var seen))
                {
                    Connect(w);
                    low[v] = Math.Min(low[v], low[w]);
                }
                else if (onStack.Contains(w))
                {
                    low[v] = Math.Min(low[v], seen);
                }
            }

            if (low[v] == index[v])
            {
                components.Add(PopComponent(stack, onStack, v));
            }
        }

        // Checked as each is reached, not filtered up front: connecting one visits others.
        foreach (var v in vertices.OrderBy(static k => k, StringComparer.Ordinal).ToList())
        {
            ConnectUnvisited(v);
        }

        void ConnectUnvisited(string v)
        {
            if (!index.ContainsKey(v))
            {
                Connect(v);
            }
        }

        return components;
    }

    private static List<string> PopComponent(Stack<string> stack, HashSet<string> onStack, string root)
    {
        var component = new List<string>();
        string popped;
        do
        {
            popped = stack.Pop();
            onStack.Remove(popped);
            component.Add(popped);
        }
        while (!string.Equals(popped, root, StringComparison.Ordinal));

        return component;
    }

    // A simple path from `start` through the component back to it: the classes of the cycle in the order they ask.
    private static List<string> PathBack(string start, HashSet<string> members, Func<string, IEnumerable<string>> next)
    {
        var path = new List<string> { start };
        var visited = new HashSet<string>(StringComparer.Ordinal) { start };

        bool Extend(string at)
        {
            foreach (var w in next(at).Where(members.Contains).OrderBy(static w => w, StringComparer.Ordinal))
            {
                if (string.Equals(w, start, StringComparison.Ordinal))
                {
                    return true;
                }

                if (visited.Add(w))
                {
                    path.Add(w);
                    if (Extend(w))
                    {
                        return true;
                    }

                    path.RemoveAt(path.Count - 1);
                }
            }

            return false;
        }

        Extend(start);
        return path;
    }
}
