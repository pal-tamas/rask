using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Generators;

public sealed partial class ComponentFactoryGenerator
{
    // Which entries a component's own code names, so that it is given those and no others.
    //
    // The words are read from SYNTAX alone: every identifier written inside a class declaration, nested types,
    // lambdas and local functions included, one record per declaration part. Nothing here binds a name, so a line
    // that does not compile yet (the one being typed) still counts, and an edit to one file leaves the words of
    // every other file as they were. A name that is only a local variable's, or a member's, is counted too: the
    // set can only be larger than what the code binds, never smaller, and the collision rules of the injection
    // (EmitHostForwarders' own members, CS0542) decide the rest exactly as they did when every entry was injected.
    //
    // Code that another generator writes into a component is not seen: a generator's output is not an input of
    // the others in the same pass. The names of such a part have to be written in the component's own code too.
    private const string EntriesAll = "All";
    private const string EntriesUsed = "Used";

    // The name the per-host injection step is tracked under, for the tests that say which hosts it wrote again.
    internal const string InjectionsStep = "EntryInjections";

    // The words of ONE declaration (one part of a partial class), and where it is so that one part can answer for the type.
    private readonly record struct TypeWords(string Key, string Path, int Start, EquatableArray<string> Names)
    {
        public bool SameDeclaration(TypeWords other) =>
            Start == other.Start && string.Equals(Path, other.Path, StringComparison.Ordinal);
    }

    // One injected member and whether it hides an inherited framework entry of its name (`new`).
    private readonly record struct Forwarder(EntryRef Entry, bool Hides);

    // The type a file is written for, with nothing the injection does not need: an edit that changes none of
    // these leaves the host's output as it was.
    private readonly record struct InjectionHost(
        string HintName,
        string Namespace,
        string TypeName,
        string TypeParameters,
        bool IsStatic,
        EquatableArray<string> EnclosingTypes);

    private readonly record struct HostInjection(InjectionHost Host, EquatableArray<Forwarder> Forwarders);

    // A host the injection can re-open, without where it is written: moving it down a line changes nothing here.
    private readonly record struct InjectableHost(
        string Key,
        string HintName,
        string Namespace,
        string TypeName,
        string TypeParameters,
        bool IsStatic,
        EquatableArray<string> EnclosingTypes,
        EquatableArray<string> MemberNames);

    // What every host is given from, compared by the lists it was built from and looked up by name and by host.
    private sealed class InjectionTable : IEquatable<InjectionTable>
    {
        public static readonly InjectionTable Empty = new(default, default, default);

        private readonly EquatableArray<EntryRef> _refs;
        private readonly EquatableArray<InjectableHost> _hosts;
        private readonly EquatableArray<string> _framework;

        public InjectionTable(EquatableArray<EntryRef> refs, EquatableArray<InjectableHost> hosts, EquatableArray<string> framework)
        {
            _refs = refs;
            _hosts = hosts;
            _framework = framework;
            ByName = new Dictionary<string, List<EntryRef>>(StringComparer.Ordinal);
            foreach (var e in refs)
            {
                if (!ByName.TryGetValue(e.Name, out var list))
                {
                    ByName[e.Name] = list = new List<EntryRef>();
                }

                list.Add(e);
            }

            HostByKey = new Dictionary<string, InjectableHost>(StringComparer.Ordinal);
            foreach (var h in hosts)
            {
                HostByKey[h.Key] = h;
            }

            Framework = new HashSet<string>(framework, StringComparer.Ordinal);
        }

        public Dictionary<string, List<EntryRef>> ByName { get; }

        public Dictionary<string, InjectableHost> HostByKey { get; }

        public HashSet<string> Framework { get; }

        public bool Equals(InjectionTable? other) =>
            other is not null && _refs.Equals(other._refs) && _hosts.Equals(other._hosts) && _framework.Equals(other._framework);

        public override bool Equals(object? obj) => Equals(obj as InjectionTable);

        public override int GetHashCode() => _refs.GetHashCode();
    }

    // The words of every part of a type together, and the part that answers for it, looked up by the type's key.
    private sealed class WordIndex : IEquatable<WordIndex>
    {
        private readonly EquatableArray<TypeWords> _parts;

        public WordIndex(EquatableArray<TypeWords> parts)
        {
            _parts = parts;
            ByKey = new Dictionary<string, (TypeWords Primary, HashSet<string> Names)>(StringComparer.Ordinal);
            foreach (var part in parts)
            {
                if (!ByKey.TryGetValue(part.Key, out var known))
                {
                    ByKey[part.Key] = (part, new HashSet<string>(part.Names, StringComparer.Ordinal));
                    continue;
                }

                known.Names.UnionWith(part.Names);
                var first = string.CompareOrdinal(part.Path, known.Primary.Path) is var byPath && (byPath < 0 || (byPath == 0 && part.Start < known.Primary.Start));
                ByKey[part.Key] = (first ? part : known.Primary, known.Names);
            }
        }

        public Dictionary<string, (TypeWords Primary, HashSet<string> Names)> ByKey { get; }

        public bool Equals(WordIndex? other) => other is not null && _parts.Equals(other._parts);

        public override bool Equals(object? obj) => Equals(obj as WordIndex);

        public override int GetHashCode() => _parts.GetHashCode();
    }

    private static IncrementalValuesProvider<TypeWords> TypeWordsOf(IncrementalGeneratorInitializationContext context) =>
        context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax type
                                    && (type.BaseList is not null || type.Modifiers.Any(SyntaxKind.PartialKeyword)),
                static (ctx, _) => WordsOf((ClassDeclarationSyntax)ctx.Node));

    private static TypeWords WordsOf(ClassDeclarationSyntax type)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var token in type.DescendantTokens().Where(static t => t.IsKind(SyntaxKind.IdentifierToken)))
        {
            names.Add(token.ValueText);
        }

        var sorted = names.ToArray();
        Array.Sort(sorted, StringComparer.Ordinal);
        return new TypeWords(SyntaxKey(type), type.SyntaxTree.FilePath, type.SpanStart, new EquatableArray<string>(sorted));
    }

    // `Demo.Outer`1.Inner` — the namespaces and types a declaration sits in, each generic type with its arity,
    // the way TypeKey writes a symbol's display name, so the two meet.
    private static string SyntaxKey(ClassDeclarationSyntax type)
    {
        var parts = new List<string>();
        for (SyntaxNode? node = type; node is not null; node = node.Parent)
        {
            switch (node)
            {
                case TypeDeclarationSyntax declared:
                    parts.Add(declared.Identifier.ValueText + Arity(declared.TypeParameterList?.Parameters.Count ?? 0));
                    break;
                case BaseTypeDeclarationSyntax declared:
                    parts.Add(declared.Identifier.ValueText);
                    break;
                case BaseNamespaceDeclarationSyntax space:
                    parts.Add(space.Name.WithoutTrivia().ToString().Replace("global::", string.Empty).Replace("@", string.Empty).Replace(" ", string.Empty));
                    break;
            }
        }

        parts.Reverse();
        return string.Join(".", parts);
    }

    private static string Arity(int count) => count == 0 ? string.Empty : "`" + count.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // A symbol's fully-qualified display name (`global::Demo.Outer<T>.Inner`) as SyntaxKey writes it (`Demo.Outer`1.Inner`).
    private static string TypeKey(string displayName)
    {
        var text = new StringBuilder(displayName.Length);
        var rest = displayName.StartsWith("global::", StringComparison.Ordinal) ? displayName.Substring("global::".Length) : displayName;
        var depth = 0;
        var arguments = 0;
        foreach (var ch in rest)
        {
            switch (ch)
            {
                case '<':
                    depth++;
                    if (depth == 1)
                    {
                        arguments = 1;
                    }

                    break;
                case '>':
                    depth--;
                    if (depth == 0)
                    {
                        text.Append(Arity(arguments));
                    }

                    break;
                case ',' when depth == 1:
                    arguments++;
                    break;
                case '@':
                    break;
                default:
                    if (depth == 0 && !char.IsWhiteSpace(ch))
                    {
                        text.Append(ch);
                    }

                    break;
            }
        }

        return text.ToString();
    }

    // A file name that tells two hosts apart: the type's own key, which a namespace cannot share with another type.
    private static string HintOf(string displayName) => "RaskBuilderConsumerEntries." + TypeKey(displayName) + ".g.cs";
}
