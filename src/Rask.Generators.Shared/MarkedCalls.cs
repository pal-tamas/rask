using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Shared;

/// <summary>
///     The calls of a project that reach a method a rule of Rask.Core's marks — <c>[Authorize]</c> on a component's, <c>[OffThread]</c>,
///     <c>[Uninterruptible]</c>.
/// </summary>
/// <remarks>
///     The marked methods' names are found first, the project's and its referenced libraries', and only a call of one of those
///     names is bound: to bind every call a project makes is to compile its bodies a second time.
/// </remarks>
internal sealed class MarkedCalls(Func<IMethodSymbol, bool> marked)
{
    private const string Core = "Rask.Core";

    // A referenced library's symbol is the same one in every compilation that references the same file.
    private readonly ConditionalWeakTable<IAssemblySymbol, string[]> _libraries = new();

    /// <summary>What <paramref name="read" /> says of each call that may reach a marked method, none where it answers null.</summary>
    public IncrementalValueProvider<EquatableArray<TCall>> Of<TCall>(
        IncrementalGeneratorInitializationContext context, Func<InvocationExpressionSyntax, SemanticModel, CancellationToken, TCall?> read)
        where TCall : class, IEquatable<TCall>
    {
        var declared = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is MethodDeclarationSyntax { AttributeLists.Count: > 0 } or LocalFunctionStatementSyntax { AttributeLists.Count: > 0 },
                (syntax, cancellation) =>
                    syntax.SemanticModel.GetDeclaredSymbol(syntax.Node, cancellation) is IMethodSymbol method && marked(method) ? method.Name : null)
            .Where(static name => name is not null)
            .Collect();

        return declared.Combine(context.CompilationProvider).Select((found, cancellation) =>
        {
            var compilation = found.Right;
            var names = new HashSet<string>(found.Left!, StringComparer.Ordinal);
            var reaches = new Dictionary<IAssemblySymbol, bool>(SymbolEqualityComparer.Default);
            foreach (var library in compilation.SourceModule.ReferencedAssemblySymbols.Where(library => ReachesCore(library, reaches)))
            {
                cancellation.ThrowIfCancellationRequested();
                names.UnionWith(_libraries.GetValue(library, of => [.. Marked(of.GlobalNamespace).Distinct(StringComparer.Ordinal)]));
            }

            return new EquatableArray<TCall>(names.Count == 0 ? [] : Calls(compilation, names, read, cancellation));
        });
    }

    private static IEnumerable<TCall> Calls<TCall>(
        Compilation compilation, HashSet<string> names, Func<InvocationExpressionSyntax, SemanticModel, CancellationToken, TCall?> read,
        CancellationToken cancellation)
        where TCall : class
    {
        foreach (var tree in compilation.SyntaxTrees)
        {
            SemanticModel? model = null;
            foreach (var call in tree.GetRoot(cancellation).DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (NameOf(call.Expression) is { } name && names.Contains(name) &&
                    read(call, model ??= compilation.GetSemanticModel(tree), cancellation) is { } reached)
                {
                    yield return reached;
                }
            }
        }
    }

    // `Remove(…)`, `page.Remove(…)`, `page?.Remove(…)`: the method's name as the call writes it; null for a call of anything else, a delegate's.
    private static string? NameOf(ExpressionSyntax called) => called switch
    {
        SimpleNameSyntax name => name.Identifier.ValueText,
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax member => member.Name.Identifier.ValueText,
        ParenthesizedExpressionSyntax inner => NameOf(inner.Expression),
        _ => null,
    };

    // The marks are Rask.Core's, and so is the component [Authorize] is asked on: a library that has one references it, itself or through another.
    private static bool ReachesCore(IAssemblySymbol library, Dictionary<IAssemblySymbol, bool> reaches)
    {
        if (reaches.TryGetValue(library, out var known))
        {
            return known;
        }

        reaches[library] = false;
        return reaches[library] = string.Equals(library.Name, Core, StringComparison.Ordinal) ||
                                  library.Modules.Any(module => module.ReferencedAssemblySymbols.Any(below => ReachesCore(below, reaches)));
    }

    private IEnumerable<string> Marked(INamespaceOrTypeSymbol within)
    {
        foreach (var member in within.GetMembers())
        {
            if (member is INamespaceOrTypeSymbol below)
            {
                foreach (var name in Marked(below))
                {
                    yield return name;
                }
            }
            else if (member is IMethodSymbol { MethodKind: MethodKind.Ordinary } method && marked(method))
            {
                yield return method.Name;
            }
        }
    }
}
