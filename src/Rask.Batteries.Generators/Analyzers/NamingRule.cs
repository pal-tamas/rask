using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     How a compilation's model names its tables and columns, as RASK192 reads it: Rask's own names, or the app's
///     <c>c.TableNames(t =&gt; t.Class)</c> and <c>c.ColumnNames(n =&gt; n.CamelCase)</c> where it states one of the names
///     <c>TableName</c> and <c>ColumnName</c> offer.
/// </summary>
/// <param name="Tables">The table rule's member (<c>Class</c>, <c>Plural</c>, …), or null where it cannot be read.</param>
/// <param name="Columns">The column rule's member (<c>CamelCase</c>, <c>SnakeCase</c>, <c>AsDeclared</c>), or null where it cannot be read.</param>
/// <param name="RasksOwn">Whether the tables, columns and constraints are all Rask's own: only then are a constraint's names known.</param>
/// <param name="HasDbSets">Whether any context declares a <c>DbSet</c>, which names its table under <c>t.AsDeclared</c>.</param>
internal sealed record NamingRule(string? Tables, string? Columns, bool RasksOwn, bool HasDbSets)
{
    private const string SnakeCasePlural = "SnakeCasePlural";
    private const string SnakeCase = "SnakeCase";
    private const string AsDeclared = "AsDeclared";

    private static readonly string[] TableRules = ["Class", "Plural", SnakeCasePlural, SnakeCase, "CamelCase", AsDeclared];
    private static readonly string[] ColumnRules = ["CamelCase", SnakeCase, AsDeclared];

    /// <summary>The rule <paramref name="compilation" /> follows, read off the syntax once per compilation.</summary>
    /// <remarks>
    ///     A rule stated as anything but <c>t =&gt; t.Member</c> — a switch, a call — or stated twice differently is one the
    ///     analyzer cannot read, and names nothing under it.
    /// </remarks>
    public static NamingRule Of(Compilation compilation, CancellationToken cancellationToken)
    {
        var tables = new HashSet<string?>(StringComparer.Ordinal);
        var columns = new HashSet<string?>(StringComparer.Ordinal);
        var constraints = false;
        var dbSets = false;

        foreach (var tree in compilation.SyntaxTrees)
        {
            var text = tree.GetText(cancellationToken).ToString();
            dbSets |= text.Contains("DbSet<");
            if (!text.Contains(".TableNames(") && !text.Contains(".ColumnNames(") && !text.Contains(".ConstraintNames("))
            {
                continue;
            }

            foreach (var call in tree.GetRoot(cancellationToken).DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                switch (call.Expression)
                {
                    case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "TableNames" }:
                        tables.Add(Member(call, TableRules));
                        break;
                    case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ColumnNames" }:
                        columns.Add(Member(call, ColumnRules));
                        break;
                    case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConstraintNames" }:
                        constraints = true;
                        break;
                }
            }
        }

        var table = tables.Count switch
        {
            0 => SnakeCasePlural,
            1 => tables.First(),
            _ => null,
        };
        var column = columns.Count switch
        {
            0 => SnakeCase,
            1 => columns.First(),
            _ => null,
        };

        return new NamingRule(table, column, tables.Count == 0 && columns.Count == 0 && !constraints, dbSets);
    }

    /// <summary>The table the rule gives the class <paramref name="className" />, or null where it cannot say.</summary>
    public string? Table(string className) => Tables switch
    {
        "Class" => className,
        "Plural" => StoreNames.ClassPlural(className),
        SnakeCasePlural => StoreNames.Table(className),
        SnakeCase => StoreNames.SnakeCase(className),
        "CamelCase" => CamelCase(className),
        AsDeclared when !HasDbSets => className,
        _ => null,
    };

    /// <summary>The column the rule gives the property at <paramref name="path" />, or null where it cannot say.</summary>
    public string? Column(IReadOnlyList<string> path) => Columns switch
    {
        "CamelCase" => CamelCase(string.Concat(path)),
        SnakeCase => StoreNames.Column(path),
        AsDeclared => string.Join("_", path),
        _ => null,
    };

    /// <summary>How a message names the table rule.</summary>
    public string SaidOfTables => string.Equals(Tables, SnakeCasePlural, StringComparison.Ordinal) && RasksOwn
        ? "the table of its class, in snake case and plural"
        : $"what TableNames(t => t.{Tables}) names its table";

    /// <summary>How a message names the column rule.</summary>
    public string SaidOfColumns => string.Equals(Columns, SnakeCase, StringComparison.Ordinal) && RasksOwn
        ? "the column of its property, in snake case"
        : $"what ColumnNames(n => n.{Columns}) names its column";

    // `t => t.Class`: the member, when it is one the rule knows.
    private static string? Member(InvocationExpressionSyntax call, string[] known) =>
        call.ArgumentList.Arguments.Count == 1 &&
        call.ArgumentList.Arguments[0] is { Expression: SimpleLambdaExpressionSyntax { Parameter.Identifier.ValueText: var parameter, ExpressionBody: MemberAccessExpressionSyntax body } } &&
        body.Expression is IdentifierNameSyntax { Identifier.ValueText: var receiver } &&
        string.Equals(receiver, parameter, StringComparison.Ordinal) &&
        Array.IndexOf(known, body.Name.Identifier.ValueText) >= 0
            ? body.Name.Identifier.ValueText
            : null;

    // JsonNamingPolicy.CamelCase, as ColumnName.CamelCase writes it: the leading capitals lowered, an acronym's last one
    // kept when a word follows it (VATNumber → vatNumber).
    private static string CamelCase(string name)
    {
        if (name.Length == 0 || !char.IsUpper(name[0]))
        {
            return name;
        }

        var chars = new StringBuilder(name);
        for (var i = 0; i < chars.Length; i++)
        {
            if (i == 1 && !char.IsUpper(chars[i]))
            {
                break;
            }

            var hasNext = i + 1 < chars.Length;
            if (i > 0 && hasNext && !char.IsUpper(chars[i + 1]))
            {
                if (chars[i + 1] == ' ')
                {
                    chars[i] = char.ToLowerInvariant(chars[i]);
                }

                break;
            }

            chars[i] = char.ToLowerInvariant(chars[i]);
        }

        return chars.ToString();
    }
}
