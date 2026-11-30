using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Generators;

public sealed partial class ComponentFactoryGenerator
{
    /// <summary>The generated class's name: <c>Markup</c>, in the project's root namespace.</summary>
    internal const string AppMarkupName = "Markup";

    // The app's OWN markup class — `Eszaf.Markup` — the one way to write markup outside a component: a test, a
    // mail or job handler, a helper. `using static Eszaf.Markup;` puts every entry the app can build in reach by
    // its bare name, as it is inside a component: the framework's tags (forwarded to Rask.Core), this project's own
    // components, and every referenced component library's. It is an injection host like any other — the same
    // entry set, the same precedence (the nearer component keeps a name a tag also has) — only `static`, and with
    // `internal` forwarders a reader can import rather than `private` ones only the host itself sees.
    //
    // Internal, so it is never a library's public surface and two assemblies' classes never meet: a test project
    // gets its own (`Eszaf.Tests.Markup`), which also carries the app it tests.
    //
    // Skipped, rather than written into a broken build, when the name is not free: a type already spells the root
    // namespace or a prefix of it (Rask.Ui's default root namespace is `Rask.Ui`, and `Rask.Ui` is the kit's
    // group class — CS0101), or a `Markup` is already there — declared in a reference the project can see (a test
    // project that shares its app's root namespace: CS0436) or by the project itself in a non-partial class. A
    // hand-written `static partial class Markup` is re-opened instead, so a project can add helpers to its own.
    private static IncrementalValueProvider<AppMarkupTarget> AppMarkupTargets(IncrementalGeneratorInitializationContext context) =>
        context.CompilationProvider.Combine(context.AnalyzerConfigOptionsProvider)
            .Select(static (pair, _) => AppMarkupTargetOf(pair.Left, pair.Right));

    private static AppMarkupTarget AppMarkupTargetOf(Compilation compilation, AnalyzerConfigOptionsProvider options)
    {
        if (options.GlobalOptions.TryGetValue("build_property.RaskMarkupClass", out var on)
            && string.Equals(on.Trim(), "false", StringComparison.OrdinalIgnoreCase))
        {
            return default;
        }

        var root = options.GlobalOptions.TryGetValue("build_property.RootNamespace", out var configured)
                   && !string.IsNullOrWhiteSpace(configured)
            ? configured.Trim()
            : CSharpNames.Namespace(compilation.AssemblyName ?? string.Empty);
        if (root.Length == 0 || !DeclaresNamespace(compilation, root) || NamespaceSpelledByAType(compilation, root))
        {
            return default;
        }

        var fullName = root + "." + AppMarkupName;
        var own = compilation.Assembly.GetTypeByMetadataName(fullName);
        if (own is not null)
        {
            return IsReopenable(own) ? new AppMarkupTarget(root) : default;
        }

        return VisibleFromAReference(compilation, fullName) ? default : new AppMarkupTarget(root);
    }

    // Every host this compilation injects into, the app's Markup class among them when it gets one.
    private static List<EntryHostDecl> HostsWithAppMarkup(
        ImmutableArray<Candidate> candidates, ImmutableArray<EntryHostDecl> extraHosts, AppMarkupTarget appMarkup)
    {
        var hosts = EntryHostDecls(candidates, extraHosts);
        if (appMarkup.Namespace is { } ns)
        {
            hosts.Add(AppMarkupHost(ns));
        }

        return hosts;
    }

    // Whether the project's own source already has the root namespace (or something under it). A library whose
    // code lives elsewhere — Rask.Mail's is all `Rask.Mailing` — must not be handed a new namespace: an internal
    // class still makes `Rask.Mail` a namespace in every referencing compilation, and there it captures the simple
    // name `Mail` from the type a using brought in.
    private static bool DeclaresNamespace(Compilation compilation, string root)
    {
        INamespaceSymbol? ns = compilation.Assembly.GlobalNamespace;
        foreach (var segment in root.Split('.'))
        {
            ns = ns?.GetNamespaceMembers().FirstOrDefault(n => string.Equals(n.Name, segment, StringComparison.Ordinal));
        }

        return ns is not null;
    }

    // `Rask.Ui` as a namespace, when `Rask.Ui` is a class: the generated `namespace Rask.Ui { … }` would be CS0101.
    private static bool NamespaceSpelledByAType(Compilation compilation, string root)
    {
        var prefix = string.Empty;
        foreach (var segment in root.Split('.'))
        {
            prefix = prefix.Length == 0 ? segment : prefix + "." + segment;
            if (compilation.GetTypeByMetadataName(prefix) is not null)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsReopenable(INamedTypeSymbol type)
    {
        if (!type.IsStatic)
        {
            return false;
        }

        foreach (var reference in type.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax() is TypeDeclarationSyntax decl
                && !decl.Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                return false;
            }
        }

        return true;
    }

    private static bool VisibleFromAReference(Compilation compilation, string fullName)
    {
        foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            if (assembly.GetTypeByMetadataName(fullName) is { } type
                && compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))
            {
                return true;
            }
        }

        return false;
    }

    // The host the app's Markup is emitted as: a static partial in the root namespace, nothing nested, nothing it
    // has to leave alone (a hand-written partial's own members are the author's to keep apart from entry names).
    private static EntryHostDecl AppMarkupHost(string ns) =>
        new("global::" + ns + "." + AppMarkupName, ns, AppMarkupName, string.Empty,
            IsPartial: true, IsNested: false, Decl: null, IsStatic: true, Delivery: Delivery.Injected,
            MemberNames: new EquatableArray<string>(Array.Empty<string>()), Imported: true);

    /// <summary>Where the project's <c>Markup</c> class goes: its namespace, or null for nowhere.</summary>
    private readonly record struct AppMarkupTarget(string? Namespace);
}
