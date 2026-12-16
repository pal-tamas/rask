using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     Writes members into a class's body as a fix needs them: after its opening brace, before its closing one, or a whole
///     body for a class with none — in the class's own indent and newline.
/// </summary>
internal static class ClassBody
{
    // The members on lines of their own before the closing brace, a blank line between each and before the first.
    internal static TextChange MembersBeforeBrace(ClassDeclarationSyntax declaration, SourceText text, List<string> members)
    {
        var indent = IndentOf(declaration, text);
        var inner = indent + "    ";
        var newline = NewlineOf(declaration);
        var open = declaration.OpenBraceToken;
        var close = declaration.CloseBraceToken;
        var closeLine = text.Lines.GetLineFromPosition(close.SpanStart);
        var written = string.Join(newline + newline, members.Select(m => inner + m));

        // The brace closing a member's line: the body opened out.
        if (text.Lines.GetLineFromPosition(open.SpanStart).LineNumber == closeLine.LineNumber ||
            text.ToString(TextSpan.FromBounds(closeLine.Start, close.SpanStart)).Trim().Length > 0)
        {
            var body = declaration.Members.Count == 0
                ? newline + written + newline + indent
                : text.ToString(TextSpan.FromBounds(open.Span.End, close.SpanStart)).TrimEnd() + newline + newline + written + newline + indent;
            return new TextChange(TextSpan.FromBounds(open.Span.End, close.SpanStart), body);
        }

        var lead = declaration.Members.Count == 0 ? "" : newline;
        return new TextChange(new TextSpan(closeLine.Start, 0), lead + written + newline);
    }

    // The members on the lines after the opening brace, a blank line before the members already there.
    internal static TextChange MembersAfterBrace(ClassDeclarationSyntax declaration, SourceText text, List<string> members)
    {
        var inner = IndentOf(declaration, text) + "    ";
        var newline = NewlineOf(declaration);
        var openLine = text.Lines.GetLineFromPosition(declaration.OpenBraceToken.SpanStart);
        var written = string.Concat(members.Select((o, i) => (i > 0 ? newline : "") + inner + o + newline));
        var tail = declaration.Members.Count > 0 ? newline : "";
        return new TextChange(new TextSpan(openLine.EndIncludingLineBreak, 0), written + tail);
    }

    // `class X : Aggregate<Guid>, IDeletable;`, or `{ }` on one line: a class whose body is written whole.
    internal static bool Bodiless(ClassDeclarationSyntax declaration, SourceText text) =>
        NoBraces(declaration) ||
        (declaration.Members.Count == 0 &&
         text.Lines.GetLineFromPosition(declaration.OpenBraceToken.SpanStart).LineNumber ==
         text.Lines.GetLineFromPosition(declaration.CloseBraceToken.SpanStart).LineNumber);

    // `class X : Aggregate<Guid>;`: no braces — a body-less declaration has no open brace at all, not a missing one.
    internal static bool NoBraces(ClassDeclarationSyntax declaration) =>
        declaration.OpenBraceToken.IsMissing || declaration.OpenBraceToken.IsKind(SyntaxKind.None);

    // The body opened out under the declaration, holding the members, a blank line between each.
    internal static TextChange NewBody(ClassDeclarationSyntax declaration, SourceText text, List<string> members)
    {
        var indent = IndentOf(declaration, text);
        var inner = indent + "    ";
        var newline = NewlineOf(declaration);
        var body = newline + indent + "{" + newline + string.Join(newline + newline, members.Select(m => inner + m)) + newline + indent + "}";
        if (NoBraces(declaration))
        {
            return new TextChange(declaration.SemicolonToken.Span, body);
        }

        var start = declaration.OpenBraceToken.SpanStart;
        while (start > 0 && text[start - 1] is ' ' or '\t')
        {
            start--;
        }

        return new TextChange(TextSpan.FromBounds(start, declaration.CloseBraceToken.Span.End), body);
    }

    internal static string NewlineOf(ClassDeclarationSyntax declaration)
    {
        var newline = declaration.SyntaxTree.GetRoot().DescendantTrivia().FirstOrDefault(static t => t.IsKind(SyntaxKind.EndOfLineTrivia)).ToString();
        return newline.Length == 0 ? "\n" : newline;
    }

    // The whitespace the class's own line starts with.
    internal static string IndentOf(ClassDeclarationSyntax declaration, SourceText text)
    {
        var line = text.Lines.GetLineFromPosition(declaration.SpanStart);
        var content = text.ToString(line.Span);
        return content.Substring(0, content.Length - content.TrimStart().Length);
    }
}
