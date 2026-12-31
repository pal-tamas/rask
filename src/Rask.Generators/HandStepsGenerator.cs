using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Generators;

/// <summary>
///     A step a component writes by hand keeps what it is told in a field: <c>this[columns] { get { _columns = columns; return this; } }</c>. When a row's key
///     keeps another instance than the one the chain ran on, that field has to go with it, as a property does. So each such field is read and written by
///     generated code (<c>Component.ReadHandSteps</c>), and Core carries it.
/// </summary>
/// <remarks>
///     Only a field nothing but steps write: it holds what the page said and nothing else. One the component writes elsewhere too holds its own state as well,
///     and nobody can say which of two instances is right about it: RASK393.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class HandStepsGenerator : IIncrementalGenerator
{
    /// <summary>RASK393: A handwritten step's field cannot go with it.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Folded : Component
    /// {
    ///     private bool _open;
    ///
    ///     public Folded Open(bool open)
    ///     {
    ///         _open = open;                                   // RASK393: the click writes it as well
    ///         return this;
    ///     }
    ///
    ///     protected override Component? Render() => Button.OnClick(() => _open = !_open)[_open ? "Less" : "More"];
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Folded : Component
    /// {
    ///     private bool _first;
    ///     private bool? _turned;                              // the reader's, once there is one
    ///
    ///     public Folded Open(bool open)
    ///     {
    ///         _first = open;
    ///         return this;
    ///     }
    ///
    ///     protected override Component? Render() => Button.OnClick(() => _turned = !(_turned ?? _first))[_turned ?? _first ? "Less" : "More"];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask393 = new(
        "RASK393",
        "A handwritten step's field cannot go with it",
        "'{0}' keeps what it is told in '{1}', {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        "Where a row's key keeps the component it had, what the page says now is carried over to it, and what the component holds itself stays. "
        + "A field that is both can't be told apart: make the step a property, or keep the component's own state in a field of its own.",
        DiagnosticHelp.Link("RASK393"));

    private const string AlsoState = "which the component writes elsewhere too: make it a property, or keep the state in a field of its own";
    private const string AddsUp = "by adding to it, so the next render adds it again: assign it whole";
    private const string ByHand = "Rask.Core.ICarriesHandSteps";
    private const string Element = "Rask.Core.Element";

    private static readonly HashSet<string> Adding = new(["Add", "AddRange", "Insert", "Push", "Enqueue", "TryAdd", "UnionWith"], System.StringComparer.Ordinal);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var components = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax type && MayHaveStep(type),
                static (ctx, ct) => Describe((ClassDeclarationSyntax)ctx.Node, ctx.SemanticModel, ct))
            .Where(static c => c is not null)
            .Select(static (c, _) => c!);

        context.RegisterSourceOutput(components, static (spc, component) =>
        {
            foreach (var refused in component.Refused)
            {
                spc.ReportDiagnostic(Diagnostic.Create(Rask393, refused.At?.ToLocation(), refused.Step, refused.Field, refused.Why));
            }

            if (component.Fields.Count > 0)
            {
                spc.AddSource(component.Hint, SourceText.From(Render(component), Encoding.UTF8));
            }
        });
    }

    // Asked of every class while typing: a member that hands back the component itself.
    private static bool MayHaveStep(ClassDeclarationSyntax type) => type.Members.Any(m => m switch
    {
        MethodDeclarationSyntax method => Returns(method, type.Identifier.ValueText) || HandsBackThis(method),
        BasePropertyDeclarationSyntax property => HandsBackThis(property),
        _ => false,
    });

    private static bool Returns(MethodDeclarationSyntax method, string type) => string.Equals(NameOf(method.ReturnType), type, System.StringComparison.Ordinal);

    private static string? NameOf(TypeSyntax type) => type switch
    {
        SimpleNameSyntax name => name.Identifier.ValueText,
        NullableTypeSyntax nullable => NameOf(nullable.ElementType),
        _ => null,
    };

    private static bool HandsBackThis(MemberDeclarationSyntax member) =>
        member.DescendantNodes(static n => n is not AnonymousFunctionExpressionSyntax).Any(static n => n is ThisExpressionSyntax { Parent: ReturnStatementSyntax or ArrowExpressionClauseSyntax });

    private static HandComponent? Describe(ClassDeclarationSyntax node, SemanticModel model, CancellationToken cancellation)
    {
        if (model.GetDeclaredSymbol(node, cancellation) is not { } type || !ComponentSymbols.InheritsFromComponent(type)
            || Bases(type).Any(static b => b.ToDisplayString() is Element)
            || type.AllInterfaces.Any(static i => i.ToDisplayString() is ByHand))
        {
            return null;
        }

        var parts = type.DeclaringSyntaxReferences.Select(r => r.GetSyntax(cancellation)).OfType<ClassDeclarationSyntax>().ToList();
        // Once for a class of several files: at the first of them that has a step.
        if (!ReferenceEquals(parts.FirstOrDefault(MayHaveStep), node))
        {
            return null;
        }

        var writes = new List<MemberWrites>();
        foreach (var member in parts.SelectMany(static p => p.Members))
        {
            cancellation.ThrowIfCancellationRequested();
            if (member is not (ConstructorDeclarationSyntax or FieldDeclarationSyntax or BaseTypeDeclarationSyntax or DelegateDeclarationSyntax))
            {
                writes.Add(MemberWrites.Of(member, type, model.Compilation.GetSemanticModel(member.SyntaxTree), IsStep(member, type), cancellation));
            }
        }

        return Settled(type, parts, writes, cancellation);
    }

    private static bool IsStep(MemberDeclarationSyntax member, INamedTypeSymbol type) =>
        !member.Modifiers.Any(SyntaxKind.StaticKeyword) && !member.Modifiers.Any(SyntaxKind.OverrideKeyword)
        && (HandsBackThis(member) || (member is MethodDeclarationSyntax method && Returns(method, type.Name)));

    private static HandComponent? Settled(INamedTypeSymbol type, List<ClassDeclarationSyntax> parts, List<MemberWrites> members, CancellationToken cancellation)
    {
        var steps = members.Where(static m => m.HandsBack).ToList();
        var reached = Reached(steps.SelectMany(static s => s.Calls), members);
        // Whatever is not a step, nor a private helper only steps reach, is the component at its own work; so is a handler written in a step.
        var own = members.Where(m => !m.HandsBack && !(m.IsPrivate && reached.Contains(m))).ToList();
        var ownReach = Reached(own.SelectMany(static o => o.Calls.Concat(o.LaterCalls)).Concat(steps.Concat(reached).SelectMany(static s => s.LaterCalls)), members);
        var elsewhere = new HashSet<ISymbol>(
            own.Concat(ownReach).SelectMany(static m => m.Writes.Concat(m.LaterWrites)).Concat(steps.Concat(reached).SelectMany(static s => s.LaterWrites)),
            SymbolEqualityComparer.Default);

        var refused = new List<RefusedField>();
        var said = new List<ISymbol>();
        foreach (var step in steps)
        {
            var written = new HashSet<ISymbol>(step.Writes.Concat(Reached(step.Calls, members).SelectMany(static m => m.Writes)), SymbolEqualityComparer.Default);
            foreach (var field in written)
            {
                if (elsewhere.Contains(field))
                {
                    refused.Add(new RefusedField(step.Name, field.Name, AlsoState, SymbolLocation.From(step.At)));
                }
                else if (!said.Contains(field, SymbolEqualityComparer.Default))
                {
                    said.Add(field);
                }
            }

            refused.AddRange(step.AddedTo.Where(f => !written.Contains(f)).Select(f => new RefusedField(step.Name, f.Name, AddsUp, SymbolLocation.From(step.At))));
        }

        cancellation.ThrowIfCancellationRequested();
        var containing = Containing(type);
        var open = parts.All(static p => p.Modifiers.Any(SyntaxKind.PartialKeyword)) && containing.All(static c => IsPartial(c));
        if (refused.Count == 0 && (said.Count == 0 || !open))
        {
            return null;
        }

        var ns = type.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() : null;
        return new HandComponent(
            FileOf(type), ns,
            new EquatableArray<string>(containing.Select(static c => Opening(c)).Concat([Opening(type)])),
            new EquatableArray<string>(open ? said.Select(static f => CSharpNames.Escape(f.Name)).OrderBy(static n => n, System.StringComparer.Ordinal) : []),
            new EquatableArray<RefusedField>(refused.GroupBy(static r => (r.Step, r.Field)).Select(static g => g.First())));
    }

    private static HashSet<MemberWrites> Reached(IEnumerable<ISymbol> calls, List<MemberWrites> members)
    {
        var found = new HashSet<MemberWrites>();
        var asked = new Stack<ISymbol>(calls);
        while (asked.Count > 0)
        {
            var symbol = asked.Pop();
            if (members.FirstOrDefault(m => SymbolEqualityComparer.Default.Equals(m.Symbol, symbol)) is { } member && found.Add(member))
            {
                foreach (var next in member.Calls)
                {
                    asked.Push(next);
                }
            }
        }

        return found;
    }

    private static IEnumerable<INamedTypeSymbol> Bases(INamedTypeSymbol type)
    {
        for (var b = type.BaseType; b is not null; b = b.BaseType)
        {
            yield return b;
        }
    }

    private static List<INamedTypeSymbol> Containing(INamedTypeSymbol type)
    {
        var around = new List<INamedTypeSymbol>();
        for (var c = type.ContainingType; c is not null; c = c.ContainingType)
        {
            around.Insert(0, c);
        }

        return around;
    }

    private static bool IsPartial(INamedTypeSymbol type) =>
        type.DeclaringSyntaxReferences.All(static r => r.GetSyntax() is TypeDeclarationSyntax declared && declared.Modifiers.Any(SyntaxKind.PartialKeyword));

    private static string Opening(INamedTypeSymbol type)
    {
        var kind = (type.IsRecord, type.TypeKind) switch
        {
            (true, TypeKind.Struct) => "record struct",
            (true, _) => "record",
            (_, TypeKind.Struct) => "struct",
            (_, TypeKind.Interface) => "interface",
            _ => "class",
        };
        var parameters = type.TypeParameters.Length == 0 ? "" : "<" + string.Join(", ", type.TypeParameters.Select(static p => CSharpNames.Escape(p.Name))) + ">";
        return "partial " + kind + " " + CSharpNames.Escape(type.Name) + parameters;
    }

    private static string FileOf(INamedTypeSymbol type) =>
        new string(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "").Select(static c => char.IsLetterOrDigit(c) || c is '.' or '_' ? c : '_').ToArray()) + ".HandSteps.g.cs";

    private static string Render(HandComponent component)
    {
        const string Hidden = "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]";
        var s = new StringBuilder("// <auto-generated/>\n#nullable enable\n\n");
        if (component.Namespace is { } ns)
        {
            s.Append("namespace ").Append(ns).Append(";\n\n");
        }

        foreach (var type in component.Types)
        {
            s.Append(type).Append("\n{\n");
        }

        s.Append("private readonly global::Rask.Core.HandSteps __handSteps = new();\n\n");
        s.Append("/// <inheritdoc />\n").Append(Hidden).Append("\nprotected override global::Rask.Core.HandSteps? HandSteps => __handSteps;\n\n");
        s.Append("/// <inheritdoc />\n").Append(Hidden).Append("\nprotected override int ReadHandSteps(object?[] said)\n{\nvar at = base.ReadHandSteps(said);\n");

        // Asked with an empty one, it only says how many there are.
        s.Append("if (at + ").Append(component.Fields.Count).Append(" > said.Length)\n{\nreturn at + ").Append(component.Fields.Count).Append(";\n}\n\n");
        foreach (var field in component.Fields)
        {
            s.Append("said[at++] = this.").Append(field).Append(";\n");
        }

        s.Append("return at;\n}\n\n/// <inheritdoc />\n").Append(Hidden).Append("\nprotected override int WriteHandSteps(object?[] said)\n{\nvar at = base.WriteHandSteps(said);\n");
        foreach (var field in component.Fields)
        {
            s.Append("this.").Append(field).Append(" = global::Rask.Core.HandSteps.As(this.").Append(field).Append(", said[at++]);\n");
        }

        s.Append("return at;\n}\n");
        foreach (var _ in component.Types)
        {
            s.Append("}\n");
        }

        return s.ToString();
    }

    private sealed record HandComponent(string Hint, string? Namespace, EquatableArray<string> Types, EquatableArray<string> Fields, EquatableArray<RefusedField> Refused);

    private sealed record RefusedField(string Step, string Field, string Why, SymbolLocation? At);

    /// <summary>What one member writes of the component's own fields and which of its methods it calls: at once, or later, in a handler it hands out.</summary>
    private sealed class MemberWrites(ISymbol? symbol, string name, Location at, bool isStep, bool isPrivate)
    {
        public ISymbol? Symbol { get; } = symbol;

        public string Name { get; } = name;

        public Location At { get; } = at;

        public bool HandsBack { get; } = isStep;

        public bool IsPrivate { get; } = isPrivate;

        public List<ISymbol> Writes { get; } = [];

        public List<ISymbol> LaterWrites { get; } = [];

        public List<ISymbol> Calls { get; } = [];

        public List<ISymbol> LaterCalls { get; } = [];

        public List<ISymbol> AddedTo { get; } = [];

        public static MemberWrites Of(MemberDeclarationSyntax member, INamedTypeSymbol type, SemanticModel model, bool isStep, CancellationToken cancellation)
        {
            var symbol = model.GetDeclaredSymbol(member, cancellation);
            var (name, at) = member switch
            {
                MethodDeclarationSyntax method => (method.Identifier.ValueText, method.Identifier.GetLocation()),
                PropertyDeclarationSyntax property => (property.Identifier.ValueText, property.Identifier.GetLocation()),
                IndexerDeclarationSyntax indexer => ("this[]", indexer.ThisKeyword.GetLocation()),
                _ => (symbol?.Name ?? "", member.GetLocation()),
            };
            var found = new MemberWrites(symbol, name, at, isStep, symbol?.DeclaredAccessibility == Accessibility.Private);
            foreach (var node in member.DescendantNodes())
            {
                var later = node.Ancestors().TakeWhile(a => a != member).Any(static a => a is AnonymousFunctionExpressionSyntax);
                foreach (var target in Targets(node, isStep))
                {
                    if (Own(target, type, model, cancellation) is { } field)
                    {
                        (later ? found.LaterWrites : found.Writes).Add(field);
                    }
                }

                if (node is not InvocationExpressionSyntax call)
                {
                    continue;
                }

                if (IsOnThis(call.Expression) && model.GetSymbolInfo(call, cancellation).Symbol is IMethodSymbol { IsStatic: false } method)
                {
                    (later ? found.LaterCalls : found.Calls).Add(method.OriginalDefinition);
                }
                else if (!later && call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: var verb, Expression: var receiver } && Adding.Contains(verb)
                         && Own(receiver, type, model, cancellation) is { } collection)
                {
                    found.AddedTo.Add(collection);
                }
            }

            return found;
        }

        private static bool IsOnThis(ExpressionSyntax called) =>
            called is SimpleNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax };

        // `_a = x`, `(_a, _b) = (x, y)`, `_a ??= x`, `_a++`, `ref _a`, `out _a`.
        private static IEnumerable<ExpressionSyntax> Targets(SyntaxNode node, bool inStep) => node switch
        {
            AssignmentExpressionSyntax { Left: TupleExpressionSyntax tuple } => tuple.Arguments.Select(static a => a.Expression),
            // A step that clears a field tells it nothing.
            AssignmentExpressionSyntax { Right.RawKind: (int)SyntaxKind.NullLiteralExpression or (int)SyntaxKind.DefaultLiteralExpression } when inStep => [],
            AssignmentExpressionSyntax assignment => [assignment.Left],
            PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PreIncrementExpression or (int)SyntaxKind.PreDecrementExpression } prefix => [prefix.Operand],
            PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PostIncrementExpression or (int)SyntaxKind.PostDecrementExpression } postfix => [postfix.Operand],
            ArgumentSyntax { RefKindKeyword.RawKind: (int)SyntaxKind.RefKeyword or (int)SyntaxKind.OutKeyword } argument => [argument.Expression],
            _ => [],
        };

        // A field of this very class, or a property only it can write; also through a struct of it: `_timing.Live = true` writes `_timing`.
        private static ISymbol? Own(ExpressionSyntax target, INamedTypeSymbol type, SemanticModel model, CancellationToken cancellation)
        {
            if (target is MemberAccessExpressionSyntax { Expression: not ThisExpressionSyntax } inner)
            {
                return model.GetTypeInfo(inner.Expression, cancellation).Type is { IsValueType: true } ? Own(inner.Expression, type, model, cancellation) : null;
            }

            if (target is not (IdentifierNameSyntax or MemberAccessExpressionSyntax))
            {
                return null;
            }

            var symbol = model.GetSymbolInfo(target, cancellation).Symbol?.OriginalDefinition;
            var isKept = symbol switch
            {
                IFieldSymbol { IsStatic: false, IsReadOnly: false } => true,
                IFieldSymbol { IsStatic: false } => target.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax },
                IPropertySymbol { IsStatic: false, SetMethod: { IsInitOnly: false, DeclaredAccessibility: not Accessibility.Public } } => true,
                _ => false,
            };
            return isKept && SymbolEqualityComparer.Default.Equals(symbol!.ContainingType, type.OriginalDefinition) ? symbol : null;
        }
    }
}
