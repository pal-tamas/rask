using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK364: the whole menu item that said `.SignOut()` becomes the item that signs out in one press —
// `Ui.MenuItem.Icon(Ui.IconName.ArrowRightStartOnRectangle).OnClick(() => User.SignOut())["Kijelentkezés"]`. Words the
// item already had (`[…]` after it) are kept; its link to a sign-out page, and the question, go.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredMenuItemSignOutCodeFixProvider))]
[Shared]
public sealed class RetiredMenuItemSignOutCodeFixProvider : RaskCodeFixProvider<InvocationExpressionSyntax>
{
    private const string Item = "Ui.MenuItem.Icon(Ui.IconName.ArrowRightStartOnRectangle).OnClick(() => User.SignOut())";

    private const string Words = "[\"Kijelentkezés\"]";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create("RASK364");

    protected override string Title => "Sign out in one press with User.SignOut()";

    protected override string EquivalenceKey => "RASK364_UserSignOut";

    protected override Task<Document> FixAsync(Document document, InvocationExpressionSyntax node, CancellationToken cancellationToken)
    {
        var whole = ChainTop(node);
        var words = whole is ElementAccessExpressionSyntax said ? said.ArgumentList.ToString() : Words;
        var item = SyntaxFactory.ParseExpression(Item + words).WithTriviaFrom(whole);
        return ReplaceNodeAsync(document, whole, item, cancellationToken);
    }

    // The item the step was written on, whole: every step and the words written after `.SignOut()` too.
    private static ExpressionSyntax ChainTop(ExpressionSyntax node)
    {
        var top = node;
        while (true)
        {
            switch (top.Parent)
            {
                case MemberAccessExpressionSyntax access when access.Expression == top && access.Parent is InvocationExpressionSyntax call:
                    top = call;
                    break;
                case ElementAccessExpressionSyntax words when words.Expression == top:
                    top = words;
                    break;
                default:
                    return top;
            }
        }
    }
}
