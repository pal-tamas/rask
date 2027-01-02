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
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK199 — a <c>= null!</c> replaced by what is true, each a Fix all of its own:
///     <list type="bullet">
///         <item>deleted, on a member of a Rask domain type CS8618 is suppressed on: <c>public ChipValidity Valid { get; private set; }</c>;</item>
///         <item><c>required</c>: <c>public required string Plate { get; init; }</c>;</item>
///         <item>nullable: <c>public string? Plate { get; set; }</c>;</item>
///         <item>a real default on an options class: <c>= "";</c> or <c>= [];</c>.</item>
///     </list>
///     The positional record is <see cref="RecordFromClassCodeFixProvider" />'s.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(NullForgivenInitializerCodeFixProvider))]
[Shared]
public sealed class NullForgivenInitializerCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK199";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var diagnostic = context.Diagnostics[0];
        if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<EqualsValueClauseSyntax>() is not { } initializer ||
            initializer.Parent is not (PropertyDeclarationSyntax or VariableDeclaratorSyntax) ||
            !diagnostic.Properties.TryGetValue("Fix", out var listed) || listed is null)
        {
            return;
        }

        foreach (var fix in listed.Split(','))
        {
            if (Rewrite(fix, initializer) is { } rewrite)
            {
                context.RegisterCodeFix(
                    CodeAction.Create(Title(fix), ct => ApplyAsync(context.Document, initializer, rewrite, ct), Id + "_" + fix),
                    diagnostic);
            }
        }
    }

    private static string Title(string fix) => fix switch
    {
        "Remove" => "Remove '= null!'",
        "Required" => "Make it 'required'",
        "Nullable" => "Make it nullable",
        "EmptyText" => "Start it as \"\"",
        _ => "Start it as []",
    };

    private static Func<SyntaxNode, SyntaxNode>? Rewrite(string fix, EqualsValueClauseSyntax initializer) => (fix, initializer.Parent) switch
    {
        ("Remove", PropertyDeclarationSyntax) => static n => PropertyInitializer.Removed((PropertyDeclarationSyntax)n),
        ("Remove", VariableDeclaratorSyntax) => static n => WithoutFieldInitializer((FieldDeclarationSyntax)n),
        ("Required", PropertyDeclarationSyntax) => static n => RequiredProperty((PropertyDeclarationSyntax)n),
        ("Required", VariableDeclaratorSyntax) => static n => RequiredField((FieldDeclarationSyntax)n),
        ("Nullable", PropertyDeclarationSyntax) => static n => NullableProperty((PropertyDeclarationSyntax)n),
        ("Nullable", VariableDeclaratorSyntax) => static n => NullableField((FieldDeclarationSyntax)n),
        ("EmptyText", PropertyDeclarationSyntax) => static n => Starting((PropertyDeclarationSyntax)n, LiteralExpression(SyntaxKind.StringLiteralExpression, Literal(""))),
        ("EmptyCollection", PropertyDeclarationSyntax) => static n => Starting((PropertyDeclarationSyntax)n, CollectionExpression()),
        _ => null,
    };

    private static async Task<Document> ApplyAsync(Document document, EqualsValueClauseSyntax initializer, Func<SyntaxNode, SyntaxNode> rewrite, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        SyntaxNode? target = initializer.Parent is VariableDeclaratorSyntax ? initializer.FirstAncestorOrSelf<FieldDeclarationSyntax>() : initializer.Parent;
        return root is null || target is null ? document : document.WithSyntaxRoot(root.ReplaceNode(target, rewrite(target)));
    }

    private static PropertyDeclarationSyntax RequiredProperty(PropertyDeclarationSyntax property)
    {
        var bare = PropertyInitializer.Removed(property);
        return bare.WithModifiers(WithRequired(bare.Modifiers));
    }

    private static FieldDeclarationSyntax RequiredField(FieldDeclarationSyntax field)
    {
        var bare = WithoutFieldInitializer(field);
        return bare.WithModifiers(WithRequired(bare.Modifiers));
    }

    private static PropertyDeclarationSyntax NullableProperty(PropertyDeclarationSyntax property)
    {
        var bare = PropertyInitializer.Removed(property);
        return bare.WithType(Nullable(bare.Type));
    }

    private static FieldDeclarationSyntax NullableField(FieldDeclarationSyntax field)
    {
        var bare = WithoutFieldInitializer(field);
        return bare.WithDeclaration(bare.Declaration.WithType(Nullable(bare.Declaration.Type)));
    }

    private static PropertyDeclarationSyntax Starting(PropertyDeclarationSyntax property, ExpressionSyntax value) =>
        property.WithInitializer(property.Initializer!.WithValue(value.WithTriviaFrom(property.Initializer.Value)));

    private static TypeSyntax Nullable(TypeSyntax type) =>
        type is NullableTypeSyntax ? type : NullableType(type.WithoutTrailingTrivia()).WithTrailingTrivia(type.GetTrailingTrivia());

    private static FieldDeclarationSyntax WithoutFieldInitializer(FieldDeclarationSyntax field)
    {
        var variable = field.Declaration.Variables[0];
        var bare = variable.WithInitializer(null).WithIdentifier(variable.Identifier.WithTrailingTrivia());
        return field.WithDeclaration(field.Declaration.WithVariables(SingletonSeparatedList(bare)));
    }

    // `public string` → `public required string`: after the access modifiers, before the rest.
    private static SyntaxTokenList WithRequired(SyntaxTokenList modifiers)
    {
        var at = modifiers.Count(static m => m.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.InternalKeyword or SyntaxKind.ProtectedKeyword or SyntaxKind.PrivateKeyword);
        return modifiers.Insert(at, Token(SyntaxKind.RequiredKeyword).WithTrailingTrivia(Space));
    }
}
