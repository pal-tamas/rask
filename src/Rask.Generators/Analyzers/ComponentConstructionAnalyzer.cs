using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using static Rask.Generators.ComponentSymbols;

namespace Rask.Generators.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ComponentConstructionAnalyzer : DiagnosticAnalyzer
{
    private const string RaskCoreAssembly = "Rask.Core";

    /// <summary>RASK014: Components must be built through a chain.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Greeting : Component
    /// {
    ///     protected override Component? Render() => P["Hello"];
    /// }
    ///
    /// public sealed partial class Shell : Component
    /// {
    ///     protected override Component? Render() => Div[new Greeting()];   // RASK014
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Greeting : Component
    /// {
    ///     protected override Component? Render() => P["Hello"];
    /// }
    ///
    /// public sealed partial class Shell : Component
    /// {
    ///     protected override Component? Render() => Div[Greeting];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask014 = new(
        "RASK014",
        "Components must be built through a chain",
        "Do not instantiate '{0}' with 'new'; name it and chain onto it instead — '{0}.Prop(value)', or '{0}' alone when it needs nothing",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A chain is how a component gets its identity, its children and its injected services: the "
                     + "first step routes through GetOrCreate, which is what lets the runtime reconcile the same "
                     + "instance across renders. 'new' skips all of it and produces an instance the runtime cannot "
                     + "match to anything, so it re-mounts every frame and never hits the render cache. It also skips "
                     + "what the chain enforces — a component whose required properties are steps cannot be "
                     + "incomplete, and 'new' can make one that is. In a test file that deliberately constructs "
                     + "components, opt out per file with '#pragma warning disable RASK014'.",
        helpLinkUri: DiagnosticHelp.Link("RASK014"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask014);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            // The rule is "construct components through the chain, not 'new'", and it exempts Rask.Core
            // because Rask.Core is what BUILDS that chain — a tag component assembling its own children
            // predates its own entry.
            if (string.Equals(start.Compilation.AssemblyName, RaskCoreAssembly, StringComparison.Ordinal))
            {
                return;
            }

            var component = start.Compilation.GetTypeByMetadataName(ComponentFullName);
            if (component is null)
            {
                return;
            }

            start.RegisterOperationAction(ctx => Analyze(ctx, component), OperationKind.ObjectCreation);
        });
    }

    private static void Analyze(OperationAnalysisContext context, INamedTypeSymbol componentType)
    {
        var op = (IObjectCreationOperation)context.Operation;
        if (op.Type is not INamedTypeSymbol type)
        {
            return;
        }

        if (!InheritsFrom(type, componentType))
        {
            return;
        }

        var location = GetNewKeywordLocation(op.Syntax) ?? op.Syntax.GetLocation();
        var namespacePrefix = GetNamespacePrefix(type);
        context.ReportDiagnostic(Diagnostic.Create(Rask014, location, EntryOf(type), namespacePrefix));
    }

    // What the chain is written with: the type's name, or for an element its tag's entry (HTMLDivElement is
    // built by `Div`; a type several tags share is named by its first).
    private static string EntryOf(INamedTypeSymbol type)
    {
        foreach (var attribute in type.GetAttributes())
        {
            if (string.Equals(attribute.AttributeClass?.ToDisplayString(), "Rask.Core.TagAttribute", StringComparison.Ordinal)
                && attribute.ConstructorArguments.Length == 1
                && attribute.ConstructorArguments[0].Value is string { Length: > 0 } tag)
            {
                foreach (var named in attribute.NamedArguments)
                {
                    if (string.Equals(named.Key, "Entry", StringComparison.Ordinal) && named.Value.Value is string entry)
                    {
                        return entry;
                    }
                }

                return char.ToUpperInvariant(tag[0]) + tag.Substring(1);
            }
        }

        return type.Name;
    }

    private static bool InheritsFrom(INamedTypeSymbol type, INamedTypeSymbol target)
    {
        for (var t = type; t is not null; t = t.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(t.OriginalDefinition, target))
            {
                return true;
            }
        }

        return false;
    }

    private static Location? GetNewKeywordLocation(SyntaxNode syntax) => syntax switch
    {
        ObjectCreationExpressionSyntax oc => oc.NewKeyword.GetLocation(),
        ImplicitObjectCreationExpressionSyntax ioc => ioc.NewKeyword.GetLocation(),
        _ => null
    };

    private static string GetNamespacePrefix(INamedTypeSymbol type)
    {
        var ns = type.ContainingNamespace;
        if (ns is null || ns.IsGlobalNamespace)
        {
            return string.Empty;
        }

        return ns.ToDisplayString() + ".";
    }
}
