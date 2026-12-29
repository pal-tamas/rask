using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK373 — <c>if (cond) throw new X();</c> where <c>X</c> is a refusal class that says nothing but its sentence:
///     <c>Conflict.When(cond, Texts.Y);</c> says the same, and <c>X</c> goes once nothing else uses it.
/// </summary>
/// <remarks>
///     <para>
///         Two shapes of <c>X</c> are reported: <c>sealed class X : Conflict { public override string Sentence =&gt; S; }</c>
///         (→ <c>Conflict.When(cond, S)</c>) and <c>sealed class X() : UnprocessableContent([new FieldFailure(S, [F])])</c>
///         with the same <c>Sentence =&gt; S</c> (→ <c>UnprocessableContent.When(cond, () =&gt; f, S)</c>, where
///         <c>() =&gt; f</c> is a member, parameter or local the throw site reaches that names <c>F</c> as a form does).
///         <c>S</c> is a string literal or a static member the throw site may read.
///     </para>
///     <para>
///         Not reported: an <c>if</c> with an <c>else</c>; a condition that declares a variable (a pattern's or an
///         <c>out var</c>, which only the <c>throw</c> leaves assigned after it); a class used as a type anywhere in the
///         compilation — a <c>catch (X)</c>, a <c>typeof</c>, a generic argument, an <c>is X</c> — which the rewrite
///         would no longer throw. The quick-fix asks the whole solution the same, tests included. A suggestion by
///         default; a warning under <c>&lt;RaskStrict&gt;</c>.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RefusalWhenAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK373";

    /// <summary>Which call the fix writes: <see cref="ConflictShape" /> or <see cref="FieldShape" />.</summary>
    public const string ShapeProperty = "Shape";

    /// <summary>The field lambda's body as the throw site writes it (<c>lastDay</c>, <c>Kind.SumInvoice</c>); field shape only.</summary>
    public const string FieldProperty = "Field";

    /// <summary>A whole-row refusal: <c>Conflict.When(cond, sentence)</c>.</summary>
    public const string ConflictShape = "Conflict";

    /// <summary>A refusal under a field: <c>UnprocessableContent.When(cond, () =&gt; field, sentence)</c>.</summary>
    public const string FieldShape = "UnprocessableContent";

    /// <summary>A refusal class that says nothing but its sentence: 'if (…) throw new {0}();' says what '{1}.When(…)' says in one line — call it, and '{0}' goes once nothing else uses it.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class OrderClosed : Conflict
    /// {
    ///     public override string Sentence => "The order is closed.";
    /// }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public bool Closed { get; private set; }
    ///
    ///     public void Place()
    ///     {
    ///         if (Closed) throw new OrderClosed();   // RASK373
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public bool Closed { get; private set; }
    ///
    ///     public void Place()
    ///     {
    ///         Conflict.When(Closed, "The order is closed.");
    ///     }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A refusal class that says nothing but its sentence",
        "'if (…) throw new {0}();' says what '{1}.When(…)' says in one line — call it, and '{0}' goes once nothing else uses it",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A refusal that carries nothing but its sentence needs no class of its own: Conflict.When(cond, "
                     + "sentence) refuses the request as a whole (409), UnprocessableContent.When(cond, () => field, "
                     + "sentence) refuses it under one field (422) — the same answer a thrown case gives, wherever the "
                     + "request came from. A class used as a type (a catch, a typeof, a test's Assert.Throws<X>) is not "
                     + "reported. A suggestion by default; a warning under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            var compilation = start.Compilation;
            if (compilation.GetTypeByMetadataName("Rask.RefusedWhen") is null ||
                compilation.GetTypeByMetadataName("Rask.Conflict") is not { } conflict ||
                compilation.GetTypeByMetadataName("Rask.UnprocessableContent") is not { } unprocessable ||
                compilation.GetTypeByMetadataName("Rask.Wire.FieldFailure") is not { } fieldFailure)
            {
                return;
            }

            var refusals = new Refusals(compilation, conflict, unprocessable, fieldFailure, start.CancellationToken);
            start.RegisterSyntaxNodeAction(refusals.Analyze, SyntaxKind.IfStatement);
        });
    }

    // One compilation's refusal classes, each read once, and the names it uses as a type.
    private sealed class Refusals(
        Compilation compilation,
        INamedTypeSymbol conflict,
        INamedTypeSymbol unprocessable,
        INamedTypeSymbol fieldFailure,
        CancellationToken cancellationToken)
    {
        private readonly ConcurrentDictionary<INamedTypeSymbol, RefusalClass?> _classes = new(SymbolEqualityComparer.Default);
        private readonly Lazy<ImmutableHashSet<string>> _typeUses = new(() => RefusalTypeUses.Names(compilation, cancellationToken));

        public void Analyze(SyntaxNodeAnalysisContext context)
        {
            var statement = (IfStatementSyntax)context.Node;
            if (statement.Else is not null ||
                ThrownCreation(statement) is not { } creation ||
                DeclaresVariable(statement.Condition) ||
                context.SemanticModel.GetTypeInfo(statement.Condition, context.CancellationToken).ConvertedType is not { SpecialType: SpecialType.System_Boolean } ||
                context.SemanticModel.GetSymbolInfo(creation.Type, context.CancellationToken).Symbol is not INamedTypeSymbol thrown ||
                _classes.GetOrAdd(thrown, Read) is not { } refusal ||
                _typeUses.Value.Contains(thrown.Name) ||
                (refusal.Member is { } member && !context.SemanticModel.IsAccessible(statement.SpanStart, member)))
            {
                return;
            }

            var properties = ImmutableDictionary<string, string?>.Empty.Add(ShapeProperty, refusal.Shape);
            if (string.Equals(refusal.Shape, FieldShape, StringComparison.Ordinal))
            {
                if (RefusalField.Written(context.SemanticModel, statement.SpanStart, refusal.Field!, context.CancellationToken) is not { } field)
                {
                    return;
                }

                properties = properties.Add(FieldProperty, field);
            }
            else if (!RefusalField.Binds(context.SemanticModel, statement.SpanStart, "Conflict.When(true, \"\");", context.CancellationToken))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(Rule, statement.GetLocation(), properties, thrown.Name, refusal.Shape));
        }

        // `x is Foo f`, `out var n`: only the throw leaves the variable assigned after the if, which a call does not.
        private static bool DeclaresVariable(ExpressionSyntax condition) =>
            condition.DescendantNodesAndSelf().Any(static node => node is SingleVariableDesignationSyntax or DeclarationExpressionSyntax);

        // `throw new X();` — alone, or the one statement of a block — with no argument and no initializer.
        private static ObjectCreationExpressionSyntax? ThrownCreation(IfStatementSyntax statement)
        {
            var body = statement.Statement is BlockSyntax { Statements.Count: 1 } block ? block.Statements[0] : statement.Statement;
            return body is ThrowStatementSyntax { Expression: ObjectCreationExpressionSyntax { Initializer: null } creation } &&
                   (creation.ArgumentList is null || creation.ArgumentList.Arguments.Count == 0)
                ? creation
                : null;
        }

        private RefusalClass? Read(INamedTypeSymbol type)
        {
            if (type is not { TypeKind: TypeKind.Class, IsSealed: true, IsGenericType: false, ContainingType: null } ||
                type.DeclaringSyntaxReferences.Length != 1 ||
                type.GetAttributes().Length > 0 ||
                type.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken) is not ClassDeclarationSyntax declaration ||
                !compilation.ContainsSyntaxTree(declaration.SyntaxTree))
            {
                return null;
            }

            // The class is usually declared in another file than the throw: its model is asked once per class.
#pragma warning disable RS1030 // the declaration lives in another tree than the node analysed; memoized per class
            var model = compilation.GetSemanticModel(declaration.SyntaxTree);
#pragma warning restore RS1030
            return RefusalClass.Read(declaration, type, model, conflict, unprocessable, fieldFailure, cancellationToken);
        }
    }
}
