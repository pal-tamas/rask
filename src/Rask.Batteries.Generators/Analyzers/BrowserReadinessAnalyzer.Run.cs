using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

public sealed partial class BrowserReadinessAnalyzer
{
    /// <summary>One compilation's analysis: its render mode, its classification of server-only symbols, and what it decided.</summary>
    private sealed class Run(RenderMode mode, ServerOnlySymbols symbols, Compilation compilation)
    {
        private readonly ConcurrentDictionary<ITypeSymbol, bool> _travels = new(SymbolEqualityComparer.Default);

        // RASK331 and RASK333 on what a component is handed and holds; RASK336 under auto.
        public void AnalyzeComponent(SymbolAnalysisContext context)
        {
            if (context.Symbol is not INamedTypeSymbol { TypeKind: TypeKind.Class } component || !QueryCalls.IsComponent(component))
            {
                return;
            }

            var handed = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
            foreach (var parameter in component.InstanceConstructors.Where(static c => !c.IsImplicitlyDeclared).SelectMany(static c => c.Parameters))
            {
                handed.Add(parameter.Type);
                if (ServerOnlySymbols.IsDbContext(parameter.Type))
                {
                    context.ReportDiagnostic(Diagnostic.Create(Rask331, parameter.Locations.FirstOrDefault(), parameter.Name, Display(parameter.Type)));
                }
                else if (ServerOnlySymbols.IsServiceProvider(parameter.Type))
                {
                    Report(context.ReportDiagnostic, Rask333, parameter.Locations.FirstOrDefault(), null, parameter.Name, "hands");
                }
            }

            foreach (var member in component.GetMembers().Where(static m => !m.IsStatic && !m.IsImplicitlyDeclared && IsWritten(m)))
            {
                var type = member switch
                {
                    IFieldSymbol { IsConst: false } field => field.Type,
                    IPropertySymbol property => property.Type,
                    _ => null,
                };

                if (ServerOnlySymbols.IsServiceProvider(type))
                {
                    Report(context.ReportDiagnostic, Rask333, member.Locations.FirstOrDefault(), null, member.Name, "holds");
                }
                else if (mode == RenderMode.Auto && member is IFieldSymbol { IsConst: false } field && !Carried(field, handed))
                {
                    var properties = OnlyNotReadonly(field) ? ImmutableDictionary<string, string?>.Empty.Add(ReadonlyProperty, "true") : null;
                    Report(context.ReportDiagnostic, Rask336, field.Locations.FirstOrDefault(), properties, field.Name, Display(field.Type));
                }
            }
        }

        // RASK332, RASK333 (passed), RASK337.
        public void AnalyzeCall(OperationAnalysisContext context)
        {
            if (!QueryCalls.IsComponent(context.ContainingSymbol.ContainingType))
            {
                return;
            }

            var call = (IInvocationOperation)context.Operation;
            var method = call.TargetMethod;
            if (IsCurrentService(method) && symbols.IsServerOnly(method.TypeArguments[0]))
            {
                var service = method.TypeArguments[0].ToMinimalDisplayString(call.SemanticModel!, call.Syntax.SpanStart);
                var properties = ImmutableDictionary<string, string?>.Empty.Add(ServiceProperty, service);
                Report(context.ReportDiagnostic, Rask332, call.Syntax.GetLocation(), properties, service);
            }

            if (mode.RunsInBrowser() && (IsFormFor(method) || IsEditor(method)))
            {
                Report(context.ReportDiagnostic, Rask337, call.Syntax.GetLocation(), null, IsEditor(method) ? Owner(method) + ".Editor(…)" : "Form.For(…)");
            }

            foreach (var passed in call.Arguments
                         .Where(static a => !a.IsImplicit && ServerOnlySymbols.IsServiceProvider(QueryCalls.Unwrap(a.Value).Type))
                         .Select(static a => a.Syntax))
            {
                Report(context.ReportDiagnostic, Rask333, passed.GetLocation(), null, passed.ToString(), "passes");
            }
        }

        // RASK333 on a local the container is kept in.
        public void AnalyzeLocal(OperationAnalysisContext context)
        {
            var declarator = (IVariableDeclaratorOperation)context.Operation;
            if (QueryCalls.IsComponent(context.ContainingSymbol.ContainingType) && ServerOnlySymbols.IsServiceProvider(declarator.Symbol.Type))
            {
                Report(context.ReportDiagnostic, Rask333, declarator.Symbol.Locations.FirstOrDefault(), null, declarator.Symbol.Name, "keeps");
            }
        }

        // RASK334 and RASK335 on what a frozen lambda takes along.
        public void AnalyzeLambda(OperationAnalysisContext context)
        {
            var lambda = (IAnonymousFunctionOperation)context.Operation;
            var component = context.ContainingSymbol.ContainingType;
            if (!QueryCalls.IsComponent(component) || !IsFrozen(lambda, component) || InsideFrozen(lambda, component))
            {
                return;
            }

            var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
            var takes = lambda.Body.DescendantsAndSelf()
                .Select(part => (Part: part, Captured: QueryAnalyzer.Captured(part, lambda.Syntax)))
                .Where(taken => taken.Captured is not null && seen.Add(taken.Captured))
                .Select(static taken => (taken.Part, Name: taken.Captured!.Name, Type: TypeOf(taken.Captured)))
                .Where(static taken => taken.Type is not null && !ServerOnlySymbols.IsServiceProvider(taken.Type));
            foreach (var (part, name, type) in takes)
            {
                if (type!.TypeKind == TypeKind.Delegate)
                {
                    Report(context.ReportDiagnostic, Rask335, part.Syntax.GetLocation(), null, name, Display(type));
                }
                else if (!Travels(type))
                {
                    Report(context.ReportDiagnostic, Rask334, part.Syntax.GetLocation(), null, name, Display(type));
                }
            }
        }

        /// <summary>
        ///     A lambda whose own body — not a lambda inside it — reaches the server: a read, an entry, a call on a service the
        ///     component is handed, a server-only symbol. Not a <c>Query</c>/<c>Command</c> lambda (RASK264 already keeps those to
        ///     component state) and not one that runs in place (<c>pumps.Select(p =&gt; …)</c>, which RASK260 reads).
        /// </summary>
        private bool IsFrozen(IAnonymousFunctionOperation lambda, INamedTypeSymbol component)
        {
            if (lambda.Parent is IDelegateCreationOperation creation && (QueryCalls.RunsInPlace(creation) || IsQueryOrCommand(creation)))
            {
                return false;
            }

            return Own(lambda.Body).Any(part => Reaches(part, component));
        }

        // One operation that reaches the server.
        private bool Reaches(IOperation part, INamedTypeSymbol component) => part switch
        {
            IAwaitOperation awaited => QueryCalls.IsDataRead(awaited),
            IInvocationOperation call => QueryCalls.IsDataRead(call) || QueryCalls.IsDataWrite(call) || IsServiceCall(call, component) ||
                                         symbols.IsServerOnly(QueryCalls.OwnerOf(call.TargetMethod)),
            IMemberReferenceOperation { Member: var member } => symbols.IsServerOnly(member.ContainingType),
            IObjectCreationOperation created => symbols.IsServerOnly(created.Type),
            _ => false,
        };

        private static ITypeSymbol? TypeOf(ISymbol captured) => captured switch
        {
            ILocalSymbol local => local.Type,
            IParameterSymbol parameter => parameter.Type,
            _ => null,
        };

        // A frozen lambda runs on the server as a whole: the lambdas inside it run there too, and take nothing across.
        private bool InsideFrozen(IAnonymousFunctionOperation lambda, INamedTypeSymbol component)
        {
            for (var parent = lambda.Parent; parent is not null; parent = parent.Parent)
            {
                if (parent is IAnonymousFunctionOperation outer && (IsFrozen(outer, component) ||
                                                                    (outer.Parent is IDelegateCreationOperation creation && IsQueryOrCommand(creation))))
                {
                    return true;
                }
            }

            return false;
        }

        // `board.StatusOf(id)`, `contexts.CreateDbContextAsync()`: a call on what the component was handed or holds.
        private bool IsServiceCall(IInvocationOperation call, INamedTypeSymbol component)
        {
            if (call.Instance is null)
            {
                return false;
            }

            var held = QueryCalls.Unwrap(call.Instance) switch
            {
                IParameterReferenceOperation { Parameter.ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor } constructor } reference
                    when SymbolEqualityComparer.Default.Equals(constructor.ContainingType, component) => reference.Type,
                IFieldReferenceOperation { Field.IsStatic: false, Instance: IInstanceReferenceOperation } field => field.Type,
                _ => null,
            };

            return held is not null && symbols.Classify(held) != SymbolReach.Browser;
        }

        // Whether a value of this type has a wire shape: what a frozen call can take along and the in-place switch can carry.
        // A class of the platform's own that reads as an object of properties (a CancellationTokenSource, a Timer, a Stream) is
        // a resource, not a value: only an app's and a library's objects travel as their properties.
        private bool Travels(ITypeSymbol type) => _travels.GetOrAdd(type, t =>
            (t is INamedTypeSymbol { Name: "CancellationToken" } token && token.ContainingNamespace?.ToDisplayString() is "System.Threading") ||
            (!symbols.IsServerOnly(t) && t.TypeKind != TypeKind.Delegate && !ServerOnlySymbols.IsServiceProvider(t) && !IsNeverCarried(t) &&
             WireShape.Classify(t, allowFile: true, compilation: compilation, unwrapValues: true) is { Kind: not WireKind.Unsupported } shape &&
             (shape.Kind != WireKind.Object || !IsPlatform(t))));

        // A tuple is a value whatever assembly it comes from: whether it travels is the wire shapes' word alone.
        private static bool IsPlatform(ITypeSymbol type) =>
            !type.IsTupleType &&
            type.OriginalDefinition.ContainingAssembly?.Name is { } name &&
            (name.StartsWith("System", StringComparison.Ordinal) || name.StartsWith("Microsoft", StringComparison.Ordinal) ||
             name is "mscorlib" or "netstandard");

        // A form's EditContext and an element reference belong to the page they were made on: never carried, whatever they hold.
        // What travels otherwise is WireShape.Classify's word alone: once ci/wire-shapes gives a ValueTuple of wire-capable members
        // and a dictionary of wire-capable keys a shape, they stop being reported here with no change to this rule.
        private static bool IsNeverCarried(ITypeSymbol type) =>
            type.OriginalDefinition is INamedTypeSymbol { Name: "EditContext" or "ElementRef" } named &&
            named.ContainingNamespace?.ToDisplayString() is "Rask.Core" or "Rask.Core.Forms";

        // A field the switch carries: a query or command (moved by its key), a service the component was handed (handed again), one
        // built only from what the component was handed (built again), or a value.
        private bool Carried(IFieldSymbol field, HashSet<ITypeSymbol> handed) =>
            QueryCalls.IsQueryType(field.Type) || QueryCalls.IsCommandType(field.Type) || handed.Contains(field.Type) || Travels(field.Type) ||
            BuiltFromHanded(field);

        // `private readonly InvoiceAttachment _attachment = new(folder);`, or the same assigned in a constructor: a read-only field whose
        // every value is made of the constructor's parameters alone — no local, no state of the component, no lambda. The switch hands
        // the parameters again, and the constructor builds it again.
        private bool BuiltFromHanded(IFieldSymbol field) => field.IsReadOnly && ValuesFromHanded(field);

        private bool ValuesFromHanded(IFieldSymbol field)
        {
            var values = Initializers(field).Concat(ConstructorAssignments(field)).ToList();
            return values.Count > 0 && values.All(IsFromHanded);
        }

        // A field that is carried once it is `readonly`, and that nothing but its initializer and the constructors assign: the
        // quick-fix makes it read-only. Not offered for a volatile or required field, which cannot be.
        private bool OnlyNotReadonly(IFieldSymbol field) =>
            field is { IsReadOnly: false, IsVolatile: false, IsRequired: false } && ValuesFromHanded(field) && !AssignedOutsideConstructors(field);

        // Whether any code of the component but a constructor's own (not a lambda or local function in one) writes the field:
        // an assignment, `++`/`--`, a deconstruction, or a `ref`/`out` argument.
        private bool AssignedOutsideConstructors(IFieldSymbol field) =>
            field.ContainingType.DeclaringSyntaxReferences
                .Select(static r => r.GetSyntax())
                .SelectMany(declaration => declaration.DescendantNodes().OfType<IdentifierNameSyntax>()
                    .Where(name => name.Identifier.ValueText == field.Name && IsWrite(name) && !InConstructorItself(name))
                    .Where(name => SymbolEqualityComparer.Default.Equals(ModelOf(name).GetSymbolInfo(name).Symbol, field)))
                .Any();

        private static bool InConstructorItself(SyntaxNode node) =>
            node.Ancestors().FirstOrDefault(static a => a is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or ConstructorDeclarationSyntax)
                is ConstructorDeclarationSyntax;

        private static bool IsWrite(IdentifierNameSyntax name)
        {
            ExpressionSyntax written = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name;
            return written.Parent switch
            {
                AssignmentExpressionSyntax assignment => assignment.Left == written,
                PrefixUnaryExpressionSyntax prefix => prefix.IsKind(SyntaxKind.PreIncrementExpression) || prefix.IsKind(SyntaxKind.PreDecrementExpression),
                PostfixUnaryExpressionSyntax postfix => postfix.IsKind(SyntaxKind.PostIncrementExpression) || postfix.IsKind(SyntaxKind.PostDecrementExpression),
                ArgumentSyntax { Parent: TupleExpressionSyntax tuple } => tuple.Parent is AssignmentExpressionSyntax deconstruction && deconstruction.Left == tuple,
                ArgumentSyntax argument => argument.RefKindKeyword.Text.Length > 0,
                RefExpressionSyntax => true,
                _ => false,
            };
        }

        private IEnumerable<IOperation> Initializers(IFieldSymbol field) =>
            field.DeclaringSyntaxReferences
                .Select(static r => r.GetSyntax())
                .OfType<VariableDeclaratorSyntax>()
                .Where(static d => d.Initializer is not null)
                .Select(d => OperationOf(d.Initializer!.Value))
                .OfType<IOperation>();

        private IEnumerable<IOperation> ConstructorAssignments(IFieldSymbol field) =>
            field.ContainingType.InstanceConstructors
                .Where(static c => !c.IsImplicitlyDeclared)
                .SelectMany(static c => c.DeclaringSyntaxReferences.Select(static r => r.GetSyntax()))
                .OfType<ConstructorDeclarationSyntax>()
                .Select(c => (SyntaxNode?)c.Body ?? c.ExpressionBody)
                .Select(body => body is null ? null : OperationOf(body))
                .OfType<IOperation>()
                .SelectMany(static body => body.DescendantsAndSelf().OfType<ISimpleAssignmentOperation>())
                .Where(assignment => QueryCalls.Unwrap(assignment.Target) is IFieldReferenceOperation { Field: var target } &&
                                     SymbolEqualityComparer.Default.Equals(target, field))
                .Select(static assignment => assignment.Value);

        // A member of a partial component may live in another file, whose tree no context of this symbol action carries a model for.
#pragma warning disable RS1030
        private IOperation? OperationOf(SyntaxNode node) => ModelOf(node).GetOperation(node);

        private SemanticModel ModelOf(SyntaxNode node) => compilation.GetSemanticModel(node.SyntaxTree);
#pragma warning restore RS1030

        private static bool IsFromHanded(IOperation value)
        {
            var parts = value.DescendantsAndSelf().ToList();
            return parts.Any(IsConstructorParameter) &&
                   !parts.Any(static part => part is ILocalReferenceOperation or IInstanceReferenceOperation or IAnonymousFunctionOperation ||
                                             (part is IParameterReferenceOperation && !IsConstructorParameter(part)));
        }

        private static bool IsConstructorParameter(IOperation part) =>
            part is IParameterReferenceOperation { Parameter.ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor } };

        private void Report(
            Action<Diagnostic> report, DiagnosticDescriptor descriptor, Location? at, ImmutableDictionary<string, string?>? properties, params object[] args) =>
            report(Diagnostic.Create(descriptor, at ?? Location.None, mode.Severity(), additionalLocations: null, properties, args));

        // The operations a lambda runs itself, not those of a lambda or local function inside it.
        private static IEnumerable<IOperation> Own(IOperation root)
        {
            var pending = new Stack<IOperation>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var operation = pending.Pop();
                yield return operation;
                foreach (var child in operation.ChildOperations.Where(static c => c is not (IAnonymousFunctionOperation or ILocalFunctionOperation)))
                {
                    pending.Push(child);
                }
            }
        }

        private static bool IsQueryOrCommand(IDelegateCreationOperation creation)
        {
            IOperation? parent = creation.Parent;
            while (parent is IConversionOperation)
            {
                parent = parent.Parent;
            }

            return parent is IArgumentOperation { Parent: IInvocationOperation { TargetMethod: var method } } &&
                   (QueryCalls.IsQuery(method) || QueryCalls.IsCommand(method));
        }

        // `Rask.Current.Service<T>()`.
        private static bool IsCurrentService(IMethodSymbol method) =>
            method is { Name: "Service", Arity: 1, IsStatic: true, ContainingType: { Name: "Current" } owner } &&
            owner.ContainingNamespace?.ToDisplayString() is "Rask";

        // `Form.For(Driver.Update, id)`: the generated extension on Rask.Core's form seed.
        private static bool IsFormFor(IMethodSymbol method) =>
            method is { Name: "For" } && (method.ReducedFrom ?? method) is { IsExtensionMethod: true, Parameters: { Length: > 0 } parameters } &&
            parameters[0].Type is { Name: "RaskSeed_Form" };

        // `Driver.Editor(…)`: the generated static extension that returns the aggregate's editor.
        private static bool IsEditor(IMethodSymbol method) =>
            method is { Name: "Editor", ReturnType: INamedTypeSymbol { Name: "UiAggregateEditor" } editor } &&
            editor.ContainingNamespace?.ToDisplayString() is "Rask";

        private static string Owner(IMethodSymbol method) => QueryCalls.OwnerOf(method)?.Name ?? method.ContainingType.Name;

        private static string Display(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

        // Declared in the app's own source, not in a file a generator wrote.
        private static bool IsWritten(ISymbol member) =>
            member.DeclaringSyntaxReferences.Length > 0 &&
            member.DeclaringSyntaxReferences.All(static r => !r.SyntaxTree.FilePath.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase));
    }
}
