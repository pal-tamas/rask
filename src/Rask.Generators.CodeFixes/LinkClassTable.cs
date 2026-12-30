using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     What the <c>Configure</c> of a class of links says of its table, as the steps of <c>b.Reference(m =&gt; m.Lamps)</c> that say the
///     same.
/// </summary>
internal sealed class LinkClassTable
{
    private readonly string _ownerColumn;
    private readonly string _targetColumn;
    private readonly HashSet<string> _owners;
    private readonly HashSet<string> _targets;

    private string? _table;
    private string? _owner;
    private string? _target;
    private string? _id;
    private string? _unique;
    private string? _onDelete;

    private LinkClassTable(string ownerColumn, string targetColumn, HashSet<string> owners, HashSet<string> targets) =>
        (_ownerColumn, _targetColumn, _owners, _targets) = (ownerColumn, targetColumn, owners, targets);

    /// <summary>
    ///     The steps, <c>.ToTable("MastLamp").KeepsRowId()</c>, empty when Rask names the table itself; or null where a name or a
    ///     line has no counterpart, and the table would not stay the one it is.
    /// </summary>
    public static string? Read(IPropertySymbol list, INamedTypeSymbol link, INamedTypeSymbol target, ClassDeclarationSyntax declared)
    {
        var owner = list.ContainingType;
        var pair = LinkClass.IdOf(link) is INamedTypeSymbol { IsTupleType: true };
        var references = link.GetMembers().OfType<IPropertySymbol>().Where(static p => !p.IsStatic).ToList();
        var reference = references.Find(p => SymbolEqualityComparer.Default.Equals(LinkClass.ReferredBy(p), target))?.Name;
        var back = pair ? null : references.Find(p => !string.Equals(p.Name, "Id", StringComparison.Ordinal) && !string.Equals(p.Name, reference, StringComparison.Ordinal));
        var toOwner = back is not null && LinkClass.ReferredBy(back) is null ? "" : "Id";
        var ownerColumn = (back?.Name ?? owner.Name) + toOwner;
        var targetColumn = (reference ?? target.Name) + "Id";
        var table = new LinkClassTable(ownerColumn, targetColumn, Names(ownerColumn, back?.Name), Names(targetColumn, reference));

        return ChainsOf(declared) is { } chains && chains.TrueForAll(table.Takes) ? table.Steps(list, owner, link, target, pair) : null;
    }

    private string? Steps(IPropertySymbol list, INamedTypeSymbol owner, INamedTypeSymbol link, INamedTypeSymbol target, bool pair)
    {
        var named = string.Equals(link.Name, owner.Name + FormListName.Singular(list.Name), StringComparison.Ordinal);
        if ((_table is null && !named) ||
            (_owner is null && !string.Equals(_ownerColumn, owner.Name + "Id", StringComparison.Ordinal)) ||
            (_target is null && !string.Equals(_targetColumn, target.Name + "Id", StringComparison.Ordinal)) ||
            (_table is null && (_owner is not null || _target is not null)))
        {
            return null;
        }

        var columns = (_owner, _target) switch
        {
            (null, null) => "",
            ({ } own, null) => $", {own}",
            (null, { } to) => $", targetColumn: {to}",
            ({ } own, { } to) => $", {own}, {to}",
        };
        return string.Concat(
            _table is null ? "" : $".ToTable({_table}{columns})",
            pair ? "" : $".KeepsRowId{Kind(owner, link)}({_id})",
            _unique,
            _onDelete);
    }

    // What a line may call the column: by the property the class has for it, or by the key that stands for it.
    private static HashSet<string> Names(string column, string? property) =>
        new(property is null ? [column] : [column, property], StringComparer.Ordinal);

    // `<int>`, where the rows are numbered and the aggregate is not, or the other way round.
    private static string Kind(INamedTypeSymbol owner, INamedTypeSymbol link)
    {
        var (own, row) = (LinkClass.IdOf(owner), LinkClass.IdOf(link)!);
        return row.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64 && !SymbolEqualityComparer.Default.Equals(own, row)
            ? $"<{row.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}>"
            : "";
    }

    // One line of the Configure: whether it is one of those that have a counterpart.
    private bool Takes(List<Call> chain) => chain[0].Name switch
    {
        "ToTable" => TakesTable(chain),
        "Property" => MemberOf(chain[0]) is { } member && chain.Skip(1).All(call => TakesColumn(member, call)),
        "HasIndex" => MemberOf(chain[0]) is { } member && TakesIndex(member, chain),
        "HasOne" => TakesReference(chain),
        _ => false,
    };

    private bool TakesTable(List<Call> chain)
    {
        _table = chain[0].Arguments[0];
        return chain.Count == 1 && chain[0].Arguments.Count == 1;
    }

    private bool TakesColumn(string member, Call call)
    {
        // How long an id is, its aggregate says: the columns here follow it.
        if (call.Name is "HasMaxLength")
        {
            return true;
        }

        if (call.Name is not "HasColumnName" || call.Arguments.Count != 1)
        {
            return false;
        }

        if (string.Equals(member, "Id", StringComparison.Ordinal))
        {
            _id = call.Arguments[0];
        }
        else if (_owners.Contains(member))
        {
            _owner = call.Arguments[0];
        }
        else if (_targets.Contains(member))
        {
            _target = call.Arguments[0];
        }
        else
        {
            return false;
        }

        return true;
    }

    private bool TakesIndex(string member, List<Call> chain)
    {
        var steps = chain.Skip(1).ToList();
        if (!steps.Exists(static s => s.Name is "IsUnique"))
        {
            return steps.Count == 0 && (_owners.Contains(member) || _targets.Contains(member));
        }

        var message = steps.Find(static s => s.Name is "Refused")?.Arguments.FirstOrDefault();
        var name = steps.Find(static s => s.Name is "HasDatabaseName")?.Arguments.FirstOrDefault();
        _unique = (message, name) switch
        {
            (null, null) => ".Unique()",
            (null, _) => $".Unique(indexName: {name})",
            (_, null) => $".Unique({message})",
            _ => $".Unique({message}, {name})",
        };
        return _targets.Contains(member) && steps.TrueForAll(static s => s.Name is "IsUnique" or "Refused" or "HasDatabaseName");
    }

    private bool TakesReference(List<Call> chain)
    {
        if (!chain.TrueForAll(static c => c.Name is "HasOne" or "WithMany" or "HasForeignKey" or "OnDelete"))
        {
            return false;
        }

        if (chain.Find(static c => c.Name is "OnDelete") is not { } delete)
        {
            return true;
        }

        _onDelete = delete.Arguments.Count == 2 ? $".OnDelete({delete.Arguments[1]})" : null;
        return delete.Arguments[0].EndsWith(".NoAction", StringComparison.Ordinal) || delete.Arguments[0].EndsWith(".Restrict", StringComparison.Ordinal);
    }

    private static string? MemberOf(Call call) =>
        call.Expressions.Count == 1 && call.Expressions[0] is LambdaExpressionSyntax { ExpressionBody: MemberAccessExpressionSyntax member }
            ? member.Name.Identifier.ValueText
            : null;

    // The lines of the class's static Configure, each as its calls; none where it has no Configure, null where a line is no chain.
    private static List<List<Call>>? ChainsOf(ClassDeclarationSyntax declared)
    {
        var configure = declared.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(static m => string.Equals(m.Identifier.ValueText, "Configure", StringComparison.Ordinal));
        if (configure is null)
        {
            return [];
        }

        var lines = configure.ExpressionBody is { } arrow
            ? [arrow.Expression]
            : configure.Body?.Statements.Select(static s => (s as ExpressionStatementSyntax)?.Expression).ToList();
        var chains = lines?.Select(static line => ChainOf(line)).ToList();
        return chains is null || chains.Contains(null) ? null : [.. chains.OfType<List<Call>>()];
    }

    private static List<Call>? ChainOf(ExpressionSyntax? line)
    {
        var calls = new List<Call>();
        while (line is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax called } call)
        {
            calls.Insert(0, new Call(called.Name.Identifier.ValueText, [.. call.ArgumentList.Arguments.Select(static a => a.Expression)]));
            line = called.Expression;
        }

        return line is IdentifierNameSyntax && calls.Count > 0 ? calls : null;
    }

    private sealed class Call(string name, List<ExpressionSyntax> expressions)
    {
        public string Name { get; } = name;

        public List<ExpressionSyntax> Expressions { get; } = expressions;

        public List<string> Arguments { get; } = [.. expressions.Select(static e => e.ToString())];
    }
}
