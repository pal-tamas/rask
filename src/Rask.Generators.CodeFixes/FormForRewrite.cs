using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Rask.Generators.CodeFixes;

// How one `Form.For(X.Op[, id]).Steps…[f => body]` becomes a plain form: the chain read off the syntax, the members off the
// generated entry the form called, and the edit's read off the aggregate's properties of the same names.
internal sealed class FormForRewrite
{
    // Steps a plain form takes as they are: the <form>'s attributes and its leave guard.
    private static readonly HashSet<string> KeptSteps = new(StringComparer.Ordinal)
    {
        "Class", "Id", "Style", "Data", "Attributes", "ConfirmLeave", "Name",
    };

    private readonly ExpressionSyntax _chain;
    private readonly TypeDeclarationSyntax _owner;
    private readonly string _form;
    private readonly List<Member> _members;
    private readonly string? _read;

    private FormForRewrite(ExpressionSyntax chain, TypeDeclarationSyntax owner, string form, List<Member> members, string? read)
    {
        _chain = chain;
        _owner = owner;
        _form = form;
        _members = members;
        _read = read;
    }

    // `Form.For(…)` where `Form` is Rask's form seed — or a `Form` nothing binds, where the analyzer's run saw the entry the
    // generator injects into the component and this document's model does not: `For` itself binds to nothing now.
    internal static bool IsFormFor(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken) =>
        call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "For" } access
        && model.GetTypeInfo(access.Expression, cancellationToken).Type switch
        {
            INamedTypeSymbol { Name: "RaskSeed_Form", ContainingNamespace: { Name: "Core", ContainingNamespace: { Name: "Rask", ContainingNamespace.IsGlobalNamespace: true } } } => true,
            null or IErrorTypeSymbol => access.Expression is IdentifierNameSyntax { Identifier.ValueText: "Form" },
            _ => false,
        };

    /// <summary>The rewrite of one form, or null where it cannot be written mechanically.</summary>
    internal static FormForRewrite? Plan(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken)
    {
        if (!IsFormFor(call, model, cancellationToken)
            || call.ArgumentList.Arguments.Count is 0 or > 2
            || call.ArgumentList.Arguments[0].Expression is not MemberAccessExpressionSyntax operation
            || model.GetSymbolInfo(operation.Expression, cancellationToken).Symbol is not INamedTypeSymbol aggregate
            || call.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } owner)
        {
            return null;
        }

        var id = call.ArgumentList.Arguments.Count == 2 ? call.ArgumentList.Arguments[1].Expression : null;
        if (Entry(aggregate, operation.Name.Identifier.ValueText, id is not null) is not { } entry)
        {
            return null;
        }

        var (chain, steps, body) = Chain(call);
        if (body is null || Lambda(body) is not { } lambda)
        {
            return null;
        }

        var parameters = entry.Parameters.Skip(id is null ? 0 : 1).Where(static p => !IsCancellation(p.Type) && !IsVersion(p.Type)).ToList();
        var members = parameters.Select(p => Member.Of(p, model, owner.SpanStart)).ToList();
        var submit = Submit(operation, id, members, steps);
        var kept = string.Concat(steps.Where(static s => KeptSteps.Contains(s.Name)).Select(static s => "." + s.Name + s.Arguments));
        var form = "Ui.Form.OnSubmit(" + submit + ")" + kept + Content(lambda);
        var read = id is null ? null : Read(id, aggregate, members, model, cancellationToken);
        return new(chain, owner, form, members, read);
    }

    /// <summary>The document's root with this form written plain, its members and its read added to the component.</summary>
    internal SyntaxNode Apply(SyntaxNode root)
    {
        var replaced = SyntaxFactory.ParseExpression(_form)
            .WithLeadingTrivia(_chain.GetLeadingTrivia())
            .WithTrailingTrivia(_chain.GetTrailingTrivia());
        var owner = _owner.ReplaceNode(_chain, replaced);
        owner = AddMembers(owner);
        owner = AddRead(owner);
        return root.ReplaceNode(_owner, owner);
    }

    // The static entry the form called: `Driver.Change(id, name, …)` for an operation on a stored one, `Driver.Register(name, …)`
    // for a factory — the one taking the most values, never the versioned, request or aggregate-taking overloads.
    // A version-less one is taken over the one taking the version the caller read; either way the call written is the
    // version-less one (`Driver.Change(id, name)`), the page keeping the version it showed.
    private static IMethodSymbol? Entry(INamedTypeSymbol aggregate, string name, bool onAStoredOne) =>
        aggregate.GetMembers(name)
            .OfType<IMethodSymbol>()
            .Where(m => m.IsStatic && m.DeclaredAccessibility == Accessibility.Public && !IsHidden(m))
            .Where(m => onAStoredOne == m.Parameters.FirstOrDefault()?.Name.Equals("id", StringComparison.Ordinal))
            .Where(m => !m.Parameters.Any(p => IsRequest(p.Type) || SymbolEqualityComparer.Default.Equals(p.Type, aggregate)))
            .OrderBy(static m => m.Parameters.Any(static p => IsVersion(p.Type)))
            .ThenByDescending(static m => m.Parameters.Length)
            .FirstOrDefault();

    // Out of `Form.For(…).A(…).B(…)[f => …]`: the whole chain, its steps in order, and the content's argument.
    private static (ExpressionSyntax Chain, List<Step> Steps, ExpressionSyntax? Body) Chain(InvocationExpressionSyntax call)
    {
        ExpressionSyntax node = call;
        var steps = new List<Step>();
        while (true)
        {
            if (node.Parent is MemberAccessExpressionSyntax access && access.Expression == node
                && access.Parent is InvocationExpressionSyntax step && step.Expression == access)
            {
                steps.Add(new Step(access.Name.Identifier.ValueText, step.ArgumentList.ToString(), step.ArgumentList.Arguments));
                node = step;
                continue;
            }

            if (node.Parent is ElementAccessExpressionSyntax content && content.Expression == node
                && content.ArgumentList.Arguments.Count == 1)
            {
                return (content, steps, content.ArgumentList.Arguments[0].Expression);
            }

            return (node, steps, null);
        }
    }

    private static LambdaParts? Lambda(ExpressionSyntax body) => body switch
    {
        SimpleLambdaExpressionSyntax { Body: ExpressionSyntax e } simple => new LambdaParts(simple.Parameter.Identifier.ValueText, e),
        ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1, Body: ExpressionSyntax e } parenthesized =>
            new LambdaParts(parenthesized.ParameterList.Parameters[0].Identifier.ValueText, e),
        _ => null,
    };

    // `[f => [a, b]]` → `[a, b]` with every `f.Name` the member `Name`.
    private static string Content(LambdaParts lambda)
    {
        var body = (ExpressionSyntax)new ModelReads(lambda.Parameter).Visit(lambda.Body);
        if (body is CollectionExpressionSyntax collection)
        {
            // A spread is handed over as the sequence it is: the children indexer takes one and draws each.
            return "[" + string.Join(", ", collection.Elements.Select(static e => e switch
            {
                ExpressionElementSyntax element => element.Expression.ToFullString().Trim(),
                SpreadElementSyntax spread => spread.Expression.ToFullString().Trim(),
                _ => e.ToFullString().Trim(),
            })) + "]";
        }

        return "[" + body.ToFullString().Trim() + "]";
    }

    // `() => Driver.Change(id, Name!, Chips)` — or, with what the form did once it saved, an async body that does it after.
    private static string Submit(MemberAccessExpressionSyntax operation, ExpressionSyntax? id, List<Member> members, List<Step> steps)
    {
        var arguments = (id is null ? Enumerable.Empty<string>() : [id.ToString()]).Concat(members.Select(static m => m.Argument));
        var call = operation.ToString() + "(" + string.Join(", ", arguments) + ")";
        var after = new List<string>();
        foreach (var step in steps)
        {
            if (step.Name == "Saved" && step.Values.Count == 1)
            {
                after.Add("Toast.Success(" + step.Values[0].Expression + ");");
            }
            else if (step.Name == "OnSaved" && step.Values.Count == 1)
            {
                after.Add(Await(step.Values[0].Expression));
            }
        }

        return after.Count == 0 ? "() => " + call : "async () => { await " + call + "; " + string.Join(" ", after) + " }";
    }

    // What `.OnSaved(…)` ran: a lambda's own body, inline, or the method group called.
    private static string Await(ExpressionSyntax handler) => handler switch
    {
        ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 0, Body: ExpressionSyntax body } lambda =>
            (lambda.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword) ? body.ToString() : "await " + body) + ";",
        ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 0, Body: BlockSyntax block } =>
            string.Join(" ", block.Statements.Select(static s => s.ToString())),
        _ => "await " + handler + "();",
    };

    // `if (DriverId is { } __id && await Driver.Find(__id) is { } __stored) { Name = __stored.Name; … }`: the edit's members
    // read off the stored aggregate, each from the property of its name a value of its type is.
    private static string? Read(ExpressionSyntax id, INamedTypeSymbol aggregate, List<Member> members, SemanticModel model, CancellationToken cancellationToken)
    {
        if (IdSource(id, model, cancellationToken) is not { } source)
        {
            return null;
        }

        var assignments = new StringBuilder();
        foreach (var member in members.Where(static m => !m.IsRows))
        {
            if (Property(aggregate, member.Name) is { } property && model.Compilation.ClassifyConversion(property.Type, member.Type).IsImplicit)
            {
                assignments.Append(member.Name).Append(" = __stored.").Append(property.Name).Append("; ");
            }
        }

        return assignments.Length == 0
            ? null
            : "if (" + source + " is { } __id && await " + aggregate.Name + ".Find(__id) is { } __stored) { " + assignments + "}";
    }

    // The id as the component holds it: a member as it is, the local `DriverId is { } id` declared as what it tested.
    private static string? IdSource(ExpressionSyntax id, SemanticModel model, CancellationToken cancellationToken)
    {
        switch (model.GetSymbolInfo(id, cancellationToken).Symbol)
        {
            case IPropertySymbol or IFieldSymbol:
                return id.ToString();
            case ILocalSymbol local when local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellationToken) is SingleVariableDesignationSyntax designation
                                         && designation.FirstAncestorOrSelf<IsPatternExpressionSyntax>() is { } test
                                         && model.GetSymbolInfo(test.Expression, cancellationToken).Symbol is IPropertySymbol or IFieldSymbol:
                return test.Expression.ToString();
            default:
                return null;
        }
    }

    private static IPropertySymbol? Property(INamedTypeSymbol aggregate, string name)
    {
        for (var type = aggregate; type is not null; type = type.BaseType)
        {
            if (type.GetMembers().OfType<IPropertySymbol>().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private TypeDeclarationSyntax AddMembers(TypeDeclarationSyntax owner)
    {
        var taken = new HashSet<string>(owner.Members.SelectMany(Names), StringComparer.Ordinal);
        var added = _members.Where(m => taken.Add(m.Name))
            .Select(static m => (MemberDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration(m.Declaration)!
                .WithAdditionalAnnotations(Formatter.Annotation))
            .ToList();
        if (added.Count == 0)
        {
            return owner;
        }

        var at = owner.Members.TakeWhile(static m => m is FieldDeclarationSyntax).Count();
        return owner.WithMembers(owner.Members.InsertRange(at, added));
    }

    private TypeDeclarationSyntax AddRead(TypeDeclarationSyntax owner)
    {
        if (_read is null || owner.ToFullString().IndexOf(_read, StringComparison.Ordinal) >= 0)
        {
            return owner;
        }

        var statement = SyntaxFactory.ParseStatement(_read).WithAdditionalAnnotations(Formatter.Annotation);
        var mount = owner.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(static m => m.Identifier.ValueText == "OnMount" && m.ParameterList.Parameters.Count == 0);
        if (mount is null)
        {
            var declared = (MemberDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration(
                    "protected override async Task OnMount() { " + _read + " }")!
                .WithAdditionalAnnotations(Formatter.Annotation);
            var at = owner.Members.TakeWhile(static m => m is FieldDeclarationSyntax or PropertyDeclarationSyntax).Count();
            return owner.WithMembers(owner.Members.Insert(at, declared));
        }

        if (!mount.Modifiers.Any(SyntaxKind.AsyncKeyword))
        {
            return owner;
        }

        // `protected override async Task OnMount() => _fuels = await …;` becomes a block, the read first.
        var block = mount.Body ?? (mount.ExpressionBody is { } arrow
            ? SyntaxFactory.Block(SyntaxFactory.ExpressionStatement(arrow.Expression))
            : null);
        return block is null
            ? owner
            : owner.ReplaceNode(mount, mount
                .WithExpressionBody(null)
                .WithSemicolonToken(default)
                .WithBody(block.WithStatements(block.Statements.Insert(0, statement)))
                .WithAdditionalAnnotations(Formatter.Annotation));
    }

    private static IEnumerable<string> Names(MemberDeclarationSyntax member) => member switch
    {
        FieldDeclarationSyntax field => field.Declaration.Variables.Select(static v => v.Identifier.ValueText),
        PropertyDeclarationSyntax property => [property.Identifier.ValueText],
        MethodDeclarationSyntax method => [method.Identifier.ValueText],
        _ => [],
    };

    private static bool IsHidden(IMethodSymbol method) =>
        method.GetAttributes().Any(static a => a.AttributeClass?.Name == "EditorBrowsableAttribute");

    private static bool IsVersion(ITypeSymbol type) => type.Name == "RowVersion";

    private static bool IsRequest(ITypeSymbol type) => type.Name.EndsWith("Request", StringComparison.Ordinal);

    private static bool IsCancellation(ITypeSymbol type) => type.Name == "CancellationToken";

    // Classes, not records: netstandard2.0 has no IsExternalInit for a record's init accessors.
    private sealed class Step(string name, string arguments, SeparatedSyntaxList<ArgumentSyntax> values)
    {
        internal string Name { get; } = name;

        internal string Arguments { get; } = arguments;

        internal SeparatedSyntaxList<ArgumentSyntax> Values { get; } = values;
    }

    private sealed class LambdaParts(string parameter, ExpressionSyntax body)
    {
        internal string Parameter { get; } = parameter;

        internal ExpressionSyntax Body { get; } = body;
    }

    // One entry parameter as the component's member: `name` is `Name`, a value the entry may not be handed as null held
    // nullable and handed on with `!`, a number or an id held as it is (empty until set), a list as a List of its rows.
    private sealed class Member(string name, ITypeSymbol type, string declaration, string argument, bool isRows)
    {
        internal string Name { get; } = name;

        internal ITypeSymbol Type { get; } = type;

        internal string Declaration { get; } = declaration;

        internal string Argument { get; } = argument;

        internal bool IsRows { get; } = isRows;

        internal static Member Of(IParameterSymbol parameter, SemanticModel model, int position)
        {
            var member = char.ToUpperInvariant(parameter.Name[0]) + parameter.Name.Substring(1);
            if (Rows(parameter.Type) is { } row)
            {
                var list = "List<" + row.ToMinimalDisplayString(model, position) + ">";
                return new(member, parameter.Type, "private " + list + " " + member + " = [];", member, isRows: true);
            }

            var display = parameter.Type.ToMinimalDisplayString(model, position);
            if (parameter.Type.IsReferenceType && parameter.Type.NullableAnnotation != NullableAnnotation.Annotated)
            {
                return new(member, parameter.Type, "private " + display + "? " + member + ";", member + "!", isRows: false);
            }

            return new(member, parameter.Type, "private " + display + " " + member + ";", member, isRows: false);
        }

        // `IReadOnlyList<PartSpec>`, `IEnumerable<PartSpec>`, `List<PartSpec>`, `PartSpec[]`: the row type, else null.
        private static ITypeSymbol? Rows(ITypeSymbol type) => type switch
        {
            IArrayTypeSymbol array => array.ElementType,
            INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named
                when named.SpecialType != SpecialType.System_Nullable_T
                     && named.AllInterfaces.Concat([named]).Any(static i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T) =>
                named.TypeArguments[0],
            _ => null,
        };
    }

    // `f.Name` → `Name`: the form's model is now the component itself.
    private sealed class ModelReads(string parameter) : CSharpSyntaxRewriter
    {
        public override SyntaxNode? VisitMemberAccessExpression(MemberAccessExpressionSyntax node)
        {
            if (node.Expression is IdentifierNameSyntax { Identifier.ValueText: var name } && name == parameter)
            {
                return SyntaxFactory.IdentifierName(node.Name.Identifier.ValueText).WithTriviaFrom(node);
            }

            return base.VisitMemberAccessExpression(node);
        }
    }
}
