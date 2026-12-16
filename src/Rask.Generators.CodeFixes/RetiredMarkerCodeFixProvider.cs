using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK351 — moves an aggregate off a retired write shape onto the public openers: a private factory becomes the public
///     opener of the same name and parameters (<see cref="PrivateFactoryCodeFixProvider.OpenerAsync" />); <c>IUpdatable</c> is taken off for
///     <c>public void Update(UpdateRequest r) =&gt; base.Update(r);</c> (unless it writes a public <c>Update</c>);
///     <c>IDeletable</c> is taken off for <c>public new void Delete() =&gt; base.Delete();</c>; <c>ISoftDeletes</c> is taken
///     off for the archive that replaces it — <c>public Moment? ArchivedAt { get; }</c> with <c>public new void Archive()
///     =&gt; base.Archive();</c> and <c>Restore()</c> on a root, <c>internal new</c> ones on a child (what it declares already
///     is kept); an aggregate with no static factory at all, which relied on the retired
///     default Create, gets <c>public static Task&lt;X&gt; Create(CreateRequest r) =&gt; Create&lt;X&gt;(r);</c>; and the class is
///     made <c>partial</c> where a request opener is written. A public <c>Delete()</c> already written is kept, given the
///     <c>new</c> it needs.
/// </summary>
/// <remarks>
///     Fix all: each marker's fix writes at a place of its own — the Create and Update openers after the class's opening
///     brace (by the first marker the class says), the Delete and the archive before its closing brace (by the first of
///     <c>IDeletable</c> and <c>ISoftDeletes</c> the class says) — so
///     the fixes of one class never touch the same text. A class with no body, or an empty one on one line, is given its
///     whole body by the first marker's fix alone.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredMarkerCodeFixProvider))]
[Shared]
public sealed class RetiredMarkerCodeFixProvider : RaskCodeFixProvider<CSharpSyntaxNode>
{
    private const string Updatable = "IUpdatable";
    private const string Deletable = "IDeletable";
    private const string SoftDeletes = "ISoftDeletes";
    private const string BelongsTo = "IBelongsTo";
    private const string Tenant = "ITenant";
    private const string User = "IUser";
    private const string TenantId = "TenantId";
    private const string TenantMember = "Tenant";
    private const string DeleteMember = "public new void Delete() => base.Delete();";
    private const string UpdateMember = "public void Update(UpdateRequest r) => base.Update(r);";
    private const string ArchivedAtMember = "public Moment? ArchivedAt { get; }";

    // The markers in the order their fixes take the openers, and the members before the closing brace.
    private static readonly string[] OpenerMarkers = [BelongsTo, Updatable, Deletable, SoftDeletes];

    // The markers that once gave an aggregate its default Create, which a class with no factory of its own is given back.
    private static readonly string[] WriteMarkers = [Updatable, Deletable, SoftDeletes];
    private static readonly string[] ClosingMarkers = [Deletable, SoftDeletes];

    // The two members archiving opens, which ISoftDeletes's fix writes where the class has none.
    private static readonly string[] ArchiveOpeners = ["Archive", "Restore"];

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK351"];

    protected override string Title => "Declare what the aggregate may be asked";

    protected override string EquivalenceKey => "RASK351_RetiredMarker";

    // One provider for every shape RASK351 names, so Fix all moves an app in one pass: a retired marker in a base list, or
    // a private factory (CrudNamesAnalyzer), which PrivateFactoryCodeFixProvider's fix makes the public opener.
    protected override Task<Document> FixAsync(Document document, CSharpSyntaxNode node, CancellationToken cancellationToken)
    {
        if (node.FirstAncestorOrSelf<SimpleBaseTypeSyntax>() is { } marker)
        {
            return FixMarkerAsync(document, marker, cancellationToken);
        }

        return node.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { } factory
            ? PrivateFactoryCodeFixProvider.OpenerAsync(document, factory, cancellationToken)
            : Task.FromResult(document);
    }

    private static async Task<Document> FixMarkerAsync(Document document, SimpleBaseTypeSyntax node, CancellationToken cancellationToken)
    {
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (node.Parent is not BaseListSyntax list || list.Parent is not ClassDeclarationSyntax declaration || NameOf(node.Type) is not { } name)
        {
            return document;
        }

        var plan = PlanOf(declaration, list, name, model?.GetDeclaredSymbol(declaration, cancellationToken));
        var changes = new List<TextChange>();
        if (name is Updatable or Deletable or SoftDeletes or BelongsTo)
        {
            changes.Add(new TextChange(Removal(list, node), ""));
        }

        if (name is BelongsTo)
        {
            changes.AddRange(TenantIdChanges(declaration, TenantOf(list)));
        }

        if (name is Tenant or User && BaseOf(list) is { } aggregate)
        {
            changes.Add(new TextChange(Removal(list, node), ""));
            changes.Add(new TextChange(aggregate.Identifier.Span, BaseFor(name)));
        }

        // A request opener needs the generated half; the Tenant property alone does not.
        if (plan.Openers.Exists(static o => !o.EndsWith(" Tenant { get; }", StringComparison.Ordinal)) &&
            !declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            changes.Add(new TextChange(new TextSpan(declaration.Keyword.SpanStart, 0), "partial "));
        }

        changes.AddRange(BodyChanges(declaration, text, plan));
        return changes.Count == 0 ? document : document.WithText(text.WithChanges(Merged(changes)));
    }

    // The changes in order, one that ends where the next starts made one with it (the marker taken off right before a
    // body written over `;` or `{ }`), so no two touch.
    private static List<TextChange> Merged(List<TextChange> changes)
    {
        var merged = new List<TextChange>();
        foreach (var change in changes.OrderBy(static c => c.Span.Start).ThenBy(static c => c.Span.End))
        {
            var last = merged.Count > 0 ? merged[merged.Count - 1] : default;
            if (merged.Count > 0 && last.Span.Length > 0 && last.Span.End == change.Span.Start)
            {
                merged[merged.Count - 1] = new TextChange(TextSpan.FromBounds(last.Span.Start, change.Span.End), last.NewText + change.NewText);
                continue;
            }

            merged.Add(change);
        }

        return merged;
    }

    /// <summary>
    ///     What one marker's fix writes into the class: the openers after the opening brace, and the members before the
    ///     closing one — the Delete and the archive.
    /// </summary>
    private sealed class Plan(List<string> openers, bool writesOpeners, bool deletes, List<string> archive, bool writesClosing)
    {
        public List<string> Openers { get; } = openers;

        public bool WritesOpeners { get; } = writesOpeners;

        public bool Deletes { get; } = deletes;

        public List<string> Archive { get; } = archive;

        public bool WritesClosing { get; } = writesClosing;
    }

    // The first marker the class says writes the openers; the first deleting one writes the Delete — so the fixes of one
    // class write at places of their own.
    private static Plan PlanOf(ClassDeclarationSyntax declaration, BaseListSyntax list, string name, ISymbol? declared)
    {
        var symbol = declared as INamedTypeSymbol;
        var aggregate = IsAggregate(symbol);
        var markers = list.Types.Select(static t => NameOf(t.Type)).OfType<string>().ToList();
        var deletes = aggregate && markers.Contains(Deletable);
        var archive = markers.Contains(SoftDeletes) ? ArchiveMembers(declaration, aggregate) : [];
        var first = Array.Find(OpenerMarkers, markers.Contains);
        var closer = Array.Find(ClosingMarkers, markers.Contains);
        var writesOpeners = string.Equals(name, first, StringComparison.Ordinal);

        var openers = new List<string>();
        if (writesOpeners && TenantOf(list) is { } tenant && !DeclaresTenant(declaration))
        {
            // The account's tenant is optional, as an administrator belongs to none; every other row's is required.
            openers.Add("public BelongsTo<" + tenant + ">" + (symbol is not null && IsAccount(symbol) ? "?" : "") + " Tenant { get; }");
        }

        if (writesOpeners && aggregate && symbol is not null && markers.Exists(m => Array.IndexOf(WriteMarkers, m) >= 0) &&
            !DeclaresFactory(symbol) && !IsAccount(symbol))
        {
            openers.Add("public static Task<" + declaration.Identifier.ValueText + "> Create(CreateRequest r) => Create<" + declaration.Identifier.ValueText + ">(r);");
        }

        if (writesOpeners && aggregate && markers.Contains(Updatable) && !WritesUpdate(declaration))
        {
            openers.Add(UpdateMember);
        }

        return new Plan(openers, writesOpeners, deletes, archive, string.Equals(name, closer, StringComparison.Ordinal));
    }

    // What archiving needs that the class does not declare yet: the ArchivedAt and the two openers — public on a root,
    // internal on a child, which its parent archives in a method of its own.
    private static List<string> ArchiveMembers(ClassDeclarationSyntax declaration, bool aggregate)
    {
        var access = aggregate ? "public" : "internal";
        var members = new List<string>();
        if (!declaration.Members.OfType<PropertyDeclarationSyntax>().Any(static p => string.Equals(p.Identifier.ValueText, "ArchivedAt", StringComparison.Ordinal)))
        {
            members.Add(ArchivedAtMember);
        }

        members.AddRange(ArchiveOpeners
            .Where(opener => !declaration.Members.OfType<MethodDeclarationSyntax>().Any(m =>
                string.Equals(m.Identifier.ValueText, opener, StringComparison.Ordinal) && m.ParameterList.Parameters.Count == 0))
            .Select(opener => access + " new void " + opener + "() => base." + opener + "();"));
        return members;
    }

    // The members the plan writes: the whole body of a class with none (by the first marker's fix alone), else the openers
    // after the opening brace and the Delete before the closing one.
    private static IEnumerable<TextChange> BodyChanges(ClassDeclarationSyntax declaration, SourceText text, Plan plan)
    {
        if (ClassBody.Bodiless(declaration, text))
        {
            var members = new List<string>(plan.Openers);
            if (plan.Deletes)
            {
                members.Add(DeleteMember);
            }

            members.AddRange(plan.Archive);

            if (plan.WritesOpeners && members.Count > 0)
            {
                yield return ClassBody.NewBody(declaration, text, members);
            }

            yield break;
        }

        if (plan.Openers.Count > 0)
        {
            yield return ClassBody.MembersAfterBrace(declaration, text, plan.Openers);
        }

        if (plan.WritesClosing)
        {
            foreach (var change in ClosingChanges(declaration, text, plan))
            {
                yield return change;
            }
        }
    }

    // `IDeletable`, `Rask.Data.IDeletable`, `global::Rask.Data.IDeletable`.
    private static string? NameOf(TypeSyntax type) => type switch
    {
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        GenericNameSyntax generic => generic.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        _ => null,
    };

    // The marker and the comma before it — or after it, when it is the first in the list.
    private static TextSpan Removal(BaseListSyntax list, SimpleBaseTypeSyntax node)
    {
        var index = list.Types.IndexOf(node);
        if (index > 0)
        {
            return TextSpan.FromBounds(list.Types.GetSeparator(index - 1).SpanStart, node.Span.End);
        }

        return TextSpan.FromBounds(node.SpanStart, list.Types.Count > 1 ? list.Types[1].SpanStart : node.Span.End);
    }

    // `Aggregate<X>` in the base list, which the tenant and the user move off for a base of their own.
    private static GenericNameSyntax? BaseOf(BaseListSyntax list) =>
        list.Types.Select(static t => t.Type is QualifiedNameSyntax { Right: GenericNameSyntax right } ? right : t.Type as GenericNameSyntax)
            .FirstOrDefault(static g => g is { Identifier.ValueText: "Aggregate", TypeArgumentList.Arguments.Count: 1 });

    // The base the marker becomes: the tenant's, or the user's — Rask.Auth's UserAggregate, which carries the account.
    private static string BaseFor(string marker) => marker is Tenant ? "TenantAggregate" : "UserAggregate";

    // The tenant `IBelongsTo<Tenant>` names in the base list, as written: `Tenant`, `Tenants.Tenant`.
    private static string? TenantOf(BaseListSyntax list) =>
        list.Types.Select(static t => t.Type is QualifiedNameSyntax { Right: GenericNameSyntax right } ? right : t.Type as GenericNameSyntax)
            .FirstOrDefault(static g => g is { Identifier.ValueText: BelongsTo, TypeArgumentList.Arguments.Count: 1 })
            ?.TypeArgumentList.Arguments[0].ToString();

    // A Tenant the class declares already: it keeps it.
    private static bool DeclaresTenant(ClassDeclarationSyntax declaration) =>
        declaration.Members.OfType<PropertyDeclarationSyntax>().Any(static p => string.Equals(p.Identifier.ValueText, TenantMember, StringComparison.Ordinal));

    // The TenantId the class declares goes — the Tenant keeps its column — and the class's own uses of it name the Tenant:
    // `c.TenantId` in its configuration is `c.Tenant`, and the relationship it wrote by hand,
    // `HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId)`, is the Tenant's own: `Reference(c => c.Tenant)`.
    // Uses in other files are the app's to move (`x.Tenant.Id`, `Where(x => x.Tenant == id)`).
    private static IEnumerable<TextChange> TenantIdChanges(ClassDeclarationSyntax declaration, string? tenant)
    {
        if (tenant is null || DeclaresTenant(declaration))
        {
            yield break;
        }

        var declared = declaration.Members.OfType<PropertyDeclarationSyntax>()
            .FirstOrDefault(static p => string.Equals(p.Identifier.ValueText, TenantId, StringComparison.Ordinal));
        if (declared is not null)
        {
            yield return new TextChange(declared.FullSpan, "");
        }

        var references = new List<TextSpan>();
        foreach (var call in declaration.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (HandWrittenTenantKey(call, tenant) is { } written)
            {
                references.Add(written.Span);
                yield return new TextChange(written.Span, written.Text);
            }
        }

        foreach (var access in declaration.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            if (string.Equals(access.Name.Identifier.ValueText, TenantId, StringComparison.Ordinal) &&
                !references.Exists(span => span.Contains(access.Span)) &&
                (declared is null || !declared.FullSpan.Contains(access.Span)))
            {
                yield return new TextChange(access.Name.Span, TenantMember);
            }
        }
    }

    // `HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId)` as `Reference(c => c.Tenant)`: the span from HasOne to
    // the HasForeignKey call's end, and what replaces it.
    private static (TextSpan Span, string Text)? HandWrittenTenantKey(InvocationExpressionSyntax call, string tenant)
    {
        // No list patterns: this assembly targets netstandard2.0, which has no System.Index.
        if (call is not { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "HasForeignKey", Expression: InvocationExpressionSyntax withMany }, ArgumentList.Arguments.Count: 1 } ||
            call.ArgumentList.Arguments[0].Expression is not LambdaExpressionSyntax key ||
            withMany is not { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "WithMany", Expression: InvocationExpressionSyntax hasOne }, ArgumentList.Arguments.Count: 0 } ||
            hasOne is not { ArgumentList.Arguments.Count: 0 } ||
            HasOneName(hasOne.Expression) is not { TypeArgumentList.Arguments.Count: 1 } name ||
            !string.Equals(Last(name.TypeArgumentList.Arguments[0].ToString()), Last(tenant), StringComparison.Ordinal) ||
            key.Body is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: TenantId } body)
        {
            return null;
        }

        var lambda = key.ToString().Replace(body.ToString(), body.Expression + "." + TenantMember);
        return (TextSpan.FromBounds(name.SpanStart, call.Span.End), "Reference(" + lambda + ")");
    }

    private static GenericNameSyntax? HasOneName(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax { Name: GenericNameSyntax { Identifier.ValueText: "HasOne" } name } => name,
        GenericNameSyntax { Identifier.ValueText: "HasOne" } name => name,
        _ => null,
    };

    private static string Last(string name) => name.Substring(name.LastIndexOf('.') + 1);

    private static bool IsAggregate(ISymbol? symbol)
    {
        for (var type = (symbol as INamedTypeSymbol)?.BaseType; type is not null; type = type.BaseType)
        {
            if (type is { Name: "Aggregate", Arity: 1 } &&
                string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // The class's last members: `public new void Delete() => base.Delete();` — or, for a Delete() it writes already, the
    // `new` that one needs to hide the protected base — and the archive.
    private static IEnumerable<TextChange> ClosingChanges(ClassDeclarationSyntax declaration, SourceText text, Plan plan)
    {
        var members = new List<string>();
        if (plan.Deletes)
        {
            if (declaration.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(IsOwnDelete) is { } own)
            {
                if (!own.Modifiers.Any(SyntaxKind.NewKeyword))
                {
                    var at = own.Modifiers.First(static m => m.IsKind(SyntaxKind.PublicKeyword)).Span.End;
                    yield return new TextChange(new TextSpan(at, 0), " new");
                }
            }
            else
            {
                members.Add(DeleteMember);
            }
        }

        members.AddRange(plan.Archive);
        if (members.Count > 0)
        {
            yield return ClassBody.MembersBeforeBrace(declaration, text, members);
        }
    }

    // A public instance Update of its own: the main edit is written, so no opener is.
    private static bool WritesUpdate(ClassDeclarationSyntax declaration) =>
        declaration.Members.OfType<MethodDeclarationSyntax>().Any(static m =>
            string.Equals(m.Identifier.ValueText, "Update", StringComparison.Ordinal) && m.Modifiers.Any(SyntaxKind.PublicKeyword) && !m.Modifiers.Any(SyntaxKind.StaticKeyword));

    // A static method that hands back the aggregate — itself, or a Task or ValueTask of it — of any accessibility.
    private static bool DeclaresFactory(INamedTypeSymbol symbol) =>
        symbol.GetMembers().OfType<IMethodSymbol>().Any(m =>
            m is { IsStatic: true, MethodKind: MethodKind.Ordinary, IsImplicitlyDeclared: false } &&
            (SymbolEqualityComparer.Default.Equals(m.ReturnType, symbol) ||
             (m.ReturnType is INamedTypeSymbol { Name: "Task" or "ValueTask", TypeArguments.Length: 1 } task &&
              SymbolEqualityComparer.Default.Equals(task.TypeArguments[0], symbol))));

    // The app's user, whose Create its account writes.
    private static bool IsAccount(INamedTypeSymbol symbol) =>
        symbol.AllInterfaces.Any(static i => string.Equals(i.Name, "IUser", StringComparison.Ordinal) && string.Equals(i.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal));

    private static bool IsOwnDelete(MethodDeclarationSyntax method) =>
        method is { Identifier.ValueText: "Delete", ParameterList.Parameters.Count: 0, TypeParameterList: null } &&
        method.Modifiers.Any(SyntaxKind.PublicKeyword) &&
        !method.Modifiers.Any(SyntaxKind.StaticKeyword);
}
