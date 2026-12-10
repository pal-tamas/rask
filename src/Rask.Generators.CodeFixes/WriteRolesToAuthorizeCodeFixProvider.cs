using System;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     Moves the roles an aggregate named in its <c>Configure</c> — gone now — to ASP.NET's own <c>[Authorize]</c>:
///     <c>b.Operation(p =&gt; p.Mark, roles: Roles.Admin)</c> becomes <c>[Authorize(Roles = Roles.Admin)]</c> on
///     <c>Mark</c>, <c>b.Operation(nameof(Create), roles: …)</c> the same on the factory, <c>b.Operation("Delete",
///     roles: …)</c> on <c>Deleting()</c> (or <c>DeletionRules()</c>), <c>b.Writes(roles: …)</c> on the aggregate, and
///     <c>[WrittenBy(…)]</c> on a class becomes <c>[Authorize(Roles = …)]</c>.
/// </summary>
/// <remarks>
///     Offered on what the old spellings meet now: <c>roles:</c> no parameter has (CS1739), <c>b.Writes</c> no member is
///     (CS1061), <c>[WrittenBy]</c> no type is (CS0246), and roles given in place (RASK227). The roles argument goes, and a call left saying nothing goes with it. No fix is offered where the write has no
///     method of its own to carry the attribute — a generated Create, Update or Delete with no hook — since putting it on
///     the aggregate would close every other write too: say <c>[Authorize]</c> on the aggregate by hand there, or add
///     the hook. Nor for <c>[WrittenBy]</c> on an interface, which <c>[Authorize]</c> cannot go on.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(WriteRolesToAuthorizeCodeFixProvider))]
[Shared]
public sealed class WriteRolesToAuthorizeCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK227";
    private const string Builder = "EntityTypeBuilder";
    private const string Title = "Say who may write it with [Authorize]";
    private const string Namespace = "Microsoft.AspNetCore.Authorization";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id, "CS1739", "CS1061", "CS0246"];

    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, diagnostics) =>
            await MoveAsync(document, diagnostics, context.CancellationToken).ConfigureAwait(false));

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return;
        }

        foreach (var diagnostic in context.Diagnostics.Where(d => Plan(root, model, d, context.CancellationToken) is not null))
        {
            context.RegisterCodeFix(
                CodeAction.Create(Title, ct => MoveAsync(context.Document, [diagnostic], ct), Id),
                diagnostic);
        }
    }

    private static async Task<Document> MoveAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return document;
        }

        var editor = await DocumentEditor.CreateAsync(document, cancellationToken).ConfigureAwait(false);
        var moved = false;
        foreach (var plan in diagnostics.Select(d => Plan(root, model, d, cancellationToken)).OfType<Move>().Distinct())
        {
            editor.AddAttribute(plan.Target, Authorize(plan.Roles));
            plan.Apply(editor);
            moved = true;
        }

        if (!moved)
        {
            return document;
        }

        var edited = editor.GetChangedDocument();
        // Where the name is read: in the first declaration, past the file's usings, as an attribute there would read it.
        var where = root.DescendantNodes().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.SpanStart ?? root.SpanStart;
        // Rask.Data's own AuthorizeAttribute, which an app that uses Rask.Data is given as the one `Authorize`, needs no using.
        if (UsingDirectives.Binds(model, where, "AuthorizeAttribute", Namespace + ".AuthorizeAttribute") ||
            UsingDirectives.Binds(model, where, "AuthorizeAttribute", "Rask.Data.AuthorizeAttribute") ||
            await edited.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not CompilationUnitSyntax unit)
        {
            return edited;
        }

        return edited.WithSyntaxRoot(UsingDirectives.With(unit, Namespace));
    }

    // What one diagnostic moves where, or null when there is nowhere to put it.
    private static Move? Plan(SyntaxNode root, SemanticModel model, Diagnostic diagnostic, CancellationToken cancellationToken)
    {
        var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
        if (node.FirstAncestorOrSelf<AttributeSyntax>() is { } attribute)
        {
            return IsWrittenBy(attribute) && attribute.Parent?.Parent is ClassDeclarationSyntax owner &&
                   attribute.ArgumentList?.Arguments.FirstOrDefault() is { } argument
                ? new Move(owner, argument.Expression, editor => editor.RemoveNode(Removed(attribute)))
                : null;
        }

        if (node.FirstAncestorOrSelf<InvocationExpressionSyntax>() is not { Expression: MemberAccessExpressionSyntax access } call ||
            call.FirstAncestorOrSelf<ClassDeclarationSyntax>() is not { } aggregate ||
            model.GetTypeInfo(access.Expression, cancellationToken).Type?.Name is not Builder)
        {
            return null;
        }

        var arguments = call.ArgumentList.Arguments;
        switch (access.Name.Identifier.ValueText)
        {
            case "Writes" when arguments.Count > 0:
                return new Move(aggregate, (Named(arguments, "roles") ?? arguments[0]).Expression, editor => Drop(editor, call));
            case "Operation" when arguments.Count > 1 && RolesOf(arguments) is { } roles &&
                                  NameOf(arguments[0].Expression, model, cancellationToken) is { } name &&
                                  MethodFor(aggregate, name) is { } method:
                return new Move(method, roles.Expression, editor => Unsay(editor, call, roles));
            default:
                return null;
        }
    }

    private static bool IsWrittenBy(AttributeSyntax attribute) =>
        attribute.Name.ToString() is "WrittenBy" or "WrittenByAttribute" or "Rask.Data.WrittenBy" or "Rask.Data.WrittenByAttribute";

    // The roles argument: named, or the second one given in place — unless that is the lambda of `forUpdate: x => x.Parts`.
    private static ArgumentSyntax? RolesOf(SeparatedSyntaxList<ArgumentSyntax> arguments) =>
        Named(arguments, "roles") ??
        (arguments[1] is { NameColon: null } second && second.Expression is not LambdaExpressionSyntax ? second : null);

    private static ArgumentSyntax? Named(SeparatedSyntaxList<ArgumentSyntax> arguments, string name) =>
        arguments.FirstOrDefault(a => string.Equals(a.NameColon?.Name.Identifier.ValueText, name, StringComparison.Ordinal));

    // `x => x.Mark`, `nameof(Create)` or `"Delete"`.
    private static string? NameOf(ExpressionSyntax operation, SemanticModel model, CancellationToken cancellationToken) =>
        operation switch
        {
            LambdaExpressionSyntax { Body: MemberAccessExpressionSyntax member } => member.Name.Identifier.ValueText,
            _ => model.GetConstantValue(operation, cancellationToken) is { HasValue: true, Value: string name } ? name : null,
        };

    // The method that carries the write's [Authorize]: its own, or the hook of a Create, Update or Delete with none.
    private static MethodDeclarationSyntax? MethodFor(ClassDeclarationSyntax aggregate, string name)
    {
        string[] candidates = name switch
        {
            "Create" => ["Create", "Creating"],
            "Update" => ["Update", "Updating"],
            "Delete" => ["Deleting", "DeletionRules"],
            _ => [name],
        };

        return candidates
            .Select(candidate => aggregate.Members.OfType<MethodDeclarationSyntax>()
                .FirstOrDefault(m => string.Equals(m.Identifier.ValueText, candidate, StringComparison.Ordinal)))
            .FirstOrDefault(static m => m is not null);
    }

    // The roles argument goes; a call left saying nothing goes whole, where it is a statement of its own.
    private static void Unsay(DocumentEditor editor, InvocationExpressionSyntax call, ArgumentSyntax roles)
    {
        if (call.ArgumentList.Arguments.Count == 2 && call.Parent is ExpressionStatementSyntax)
        {
            Drop(editor, call);
            return;
        }

        editor.RemoveNode(roles);
    }

    // `b.Writes(…);` goes; as the expression body of Configure, Configure goes with it.
    private static void Drop(DocumentEditor editor, InvocationExpressionSyntax call)
    {
        switch (call.Parent)
        {
            case ExpressionStatementSyntax statement:
                editor.RemoveNode(statement);
                break;
            case ArrowExpressionClauseSyntax { Parent: MethodDeclarationSyntax configure }:
                editor.RemoveNode(configure);
                break;
        }
    }

    // The attribute, or its whole list when it is the list's only one.
    private static SyntaxNode Removed(AttributeSyntax attribute) =>
        attribute.Parent is AttributeListSyntax { Attributes.Count: 1 } list ? list : attribute;

    private static AttributeListSyntax Authorize(ExpressionSyntax roles) =>
        SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(
            SyntaxFactory.Attribute(
                SyntaxFactory.IdentifierName("Authorize"),
                SyntaxFactory.AttributeArgumentList(SyntaxFactory.SingletonSeparatedList(
                    SyntaxFactory.AttributeArgument(
                        SyntaxFactory.NameEquals(SyntaxFactory.IdentifierName("Roles")),
                        null,
                        roles.WithoutTrivia()))))));

    /// <summary>One move: the declaration the attribute goes on, the roles it says, and what is taken out of the source.</summary>
    private sealed class Move(SyntaxNode target, ExpressionSyntax roles, Action<DocumentEditor> apply)
    {
        public SyntaxNode Target { get; } = target;

        public ExpressionSyntax Roles { get; } = roles;

        public Action<DocumentEditor> Apply { get; } = apply;
    }
}
