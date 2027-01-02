using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

public sealed partial class ReadModelGenerator
{
    private const string Linq = "global::System.Linq.Enumerable.";

    /// <summary>RASK302: A HasOne or BelongsToThrough cannot be read.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed class Order : Aggregate<int>
    /// {
    ///     private Order() { }
    ///
    ///     public HasOne<OrderNote> Note { get; }   // RASK302
    /// }
    ///
    /// public sealed class OrderNote : Aggregate<int>
    /// {
    ///     private OrderNote() { }
    ///
    ///     public int OrderId { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<OrderNote> b) =>
    ///         b.HasOne<Order>().WithMany().HasForeignKey(n => n.OrderId);
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed class Order : Aggregate<int>
    /// {
    ///     private Order() { }
    ///
    ///     public HasOne<OrderNote> Note { get; }
    /// }
    ///
    /// public sealed class OrderNote : Aggregate<int>
    /// {
    ///     private OrderNote() { }
    ///
    ///     public int OrderId { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<OrderNote> b) =>
    ///         b.HasOne<Order>().WithOne().HasForeignKey<OrderNote>(n => n.OrderId);
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask302 = new(
        "RASK302",
        "A HasOne or BelongsToThrough cannot be read",
        "'{0}.{1}' ({2}) {3}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A HasOne<X> reads the one row of X whose reference to the entity a unique index covers alone; a "
                     + "BelongsToThrough<X, Via> reads X through Via, which holds a reference to the entity and one to X (or is "
                     + "a child of X). With no such path, or two, there is nothing to read. Either is declared { get; }: "
                     + "nothing writes it, so a setter is refused too.",
        helpLinkUri: DiagnosticHelp.Link("RASK302"));

    // Each face's HasOne navigations, by the face: the path each is read through, among the navigations the faces have —
    // the target's uniquely indexed reference to it (HasOne), or the link's reference to it and to the target
    // (BelongsToThrough, the link named by its second type argument). No path, two, or a setter is RASK302.
    private static Dictionary<string, List<HasOneNavigation>> HasOneNavigations(
        SourceProductionContext context,
        List<(ReadShape Shape, List<ReadNavigation> Navigations)> mappings,
        Dictionary<string, List<(string RootReadType, string Name)>> inverses,
        Dictionary<string, List<(string Name, string SourceReadType, string ForeignKey)>> reverses,
        Dictionary<string, List<Link>> links)
    {
        var found = new Dictionary<string, List<HasOneNavigation>>(StringComparer.Ordinal);
        var bySource = mappings.GroupBy(static m => m.Shape.SourceTypeName, StringComparer.Ordinal)
            .ToDictionary(static g => g.Key, static g => g.First(), StringComparer.Ordinal);

        foreach (var (owner, navigations) in mappings.Where(static m => m.Shape.HasOne.Count > 0))
        {
            var list = found[owner.FullyQualifiedName] = [];
            foreach (var hasOne in owner.HasOne)
            {
                if (Refusal(owner, navigations, inverses, reverses, hasOne, bySource) is { } refusal)
                {
                    Report(context, owner, hasOne, refusal);
                    if (bySource.TryGetValue(hasOne.TargetTypeName, out var known))
                    {
                        list.Add(new HasOneNavigation(hasOne.Name, known.Shape.FullyQualifiedName, null, null, null));
                    }

                    continue;
                }

                var target = bySource[hasOne.TargetTypeName];
                var paths = hasOne.ViaTypeName is { } via
                    ? Through(owner, target.Shape, bySource[via], inverses)
                    : Direct(owner, target, links[target.Shape.FullyQualifiedName]);

                if (paths.Count == 1 && paths[0].Read is { } read)
                {
                    list.Add(new HasOneNavigation(hasOne.Name, target.Shape.FullyQualifiedName, paths[0].Description, read, paths[0].Include!));
                    continue;
                }

                Report(context, owner, hasOne, Problem(owner, hasOne, paths, target.Shape));
                list.Add(new HasOneNavigation(hasOne.Name, target.Shape.FullyQualifiedName, null, null, null));
            }
        }

        return found;
    }

    // What makes the HasOne unreadable before any path is looked for, or null.
    private static string? Refusal(
        ReadShape owner,
        List<ReadNavigation> navigations,
        Dictionary<string, List<(string RootReadType, string Name)>> inverses,
        Dictionary<string, List<(string Name, string SourceReadType, string ForeignKey)>> reverses,
        ReadHasOne hasOne,
        Dictionary<string, (ReadShape Shape, List<ReadNavigation> Navigations)> bySource)
    {
        if (hasOne.Settable)
        {
            return "has a setter, and nothing writes it: declare it { get; }";
        }

        if (!bySource.ContainsKey(hasOne.TargetTypeName))
        {
            return "reads no entity with a read face: name a mapped entity";
        }

        if (hasOne.ViaTypeName is { } via && !bySource.ContainsKey(via))
        {
            return $"is read through '{Simple(via)}', which is no entity with a read face: name a mapped link entity";
        }

        return NameTaken(owner, navigations, inverses, reverses, hasOne.Name)
            ? "names a member the read face already has: rename it"
            : null;
    }

    private static string Problem(ReadShape owner, ReadHasOne hasOne, List<HasOnePath> paths, ReadShape target)
    {
        if (hasOne.ViaTypeName is { } via)
        {
            return paths.Count switch
            {
                0 => $"finds no path through '{Simple(via)}': it needs a reference to {owner.SourceName} and one to {Simple(hasOne.TargetTypeName)} (or to be a child of it)",
                1 => NoCollection(owner, paths[0]),
                _ => $"finds {paths.Count} paths through '{Simple(via)}' — {string.Join(", ", paths.Select(static p => p.Description))}: keep one reference to each",
            };
        }

        return paths.Count switch
        {
            0 when target.Links.FirstOrDefault(l => string.Equals(l.TargetTypeName, owner.SourceTypeName, StringComparison.Ordinal)) is { } list =>
                $"finds '{target.SourceName}.{list.Name}', which several {target.SourceName} rows may name one {owner.SourceName} in: "
                + $"say b.Reference(x => x.{list.Name}).Unique() in {target.SourceName}.Configure",
            0 => $"finds no reference to {owner.SourceName} on {Simple(hasOne.TargetTypeName)} that a unique index covers alone: "
                 + "index it unique (one row at most may name it), or read it through a link with BelongsToThrough<X, Via>",
            1 => NoCollection(owner, paths[0]),
            _ => $"finds {paths.Count} references to {owner.SourceName} — {string.Join(", ", paths.Select(static p => p.Description))}: keep one unique",
        };
    }

    private static string NoCollection(ReadShape owner, HasOnePath path) =>
        $"goes {path.Description}, but {owner.SourceName}'s read face has no collection of those rows (RASK108): rename the clashing member";

    private static void Report(SourceProductionContext context, ReadShape owner, ReadHasOne hasOne, string problem) =>
        context.ReportDiagnostic(Diagnostic.Create(
            Rask302,
            owner.Location?.ToLocation(),
            owner.SourceName,
            hasOne.Name,
            hasOne.ViaTypeName is { } via
                ? $"BelongsToThrough<{Simple(hasOne.TargetTypeName)}, {Simple(via)}>"
                : $"HasOne<{Simple(hasOne.TargetTypeName)}>",
            problem));

    private static string Simple(string type) => type.Substring(type.LastIndexOf('.') + 1);

    // HasOne: the target's own reference to the owner, which a unique index covers alone — one of its columns, or a list of them.
    private static List<HasOnePath> Direct(
        ReadShape owner, (ReadShape Shape, List<ReadNavigation> Navigations) target, List<Link> links) =>
        [.. target.Navigations.Where(n => Points(n, owner)).Select(static n => (Name: n.ForeignKey, n.Inverse))
            .Concat(links.Where(l => ReferenceEquals(l.Target, owner)).Select(static l => (l.Name, l.Inverse)))
            .Where(back => target.Shape.UniqueKeys.Contains(back.Name, StringComparer.Ordinal))
            .Select(back => new HasOnePath(
                $"{target.Shape.SourceName}.{back.Name}",
                back.Inverse is null ? null : row => Linq + "FirstOrDefault(" + row + back.Inverse + ")",
                back.Inverse))];

    // BelongsToThrough: the link's reference to the owner, then its reference — or its way back to its root — to the target.
    private static List<HasOnePath> Through(
        ReadShape owner,
        ReadShape target,
        (ReadShape Shape, List<ReadNavigation> Navigations) link,
        Dictionary<string, List<(string RootReadType, string Name)>> inverses)
    {
        var ends = link.Navigations.Where(n => string.Equals(n.TargetReadType, target.FullyQualifiedName, StringComparison.Ordinal))
            .Select(static n => n.Name)
            .Concat(inverses.TryGetValue(link.Shape.FullyQualifiedName, out var roots)
                ? roots.Where(r => string.Equals(r.RootReadType, target.FullyQualifiedName, StringComparison.Ordinal)).Select(static r => r.Name)
                : [])
            .ToList();

        return [.. link.Navigations.Where(n => Points(n, owner)).SelectMany(back => ends.Select(end => new HasOnePath(
            $"{link.Shape.SourceName}.{back.ForeignKey} → {link.Shape.SourceName}.{end}",
            back.Inverse is null ? null : row => Linq + "FirstOrDefault(" + Linq + "Select(" + row + back.Inverse + ", link => link." + end + "))",
            back.Inverse is null ? null : back.Inverse + "." + end)))];
    }

    private static bool Points(ReadNavigation navigation, ReadShape owner) =>
        string.Equals(navigation.TargetReadType, owner.FullyQualifiedName, StringComparison.Ordinal);

    private static bool NameTaken(
        ReadShape owner,
        List<ReadNavigation> navigations,
        Dictionary<string, List<(string RootReadType, string Name)>> inverses,
        Dictionary<string, List<(string Name, string SourceReadType, string ForeignKey)>> reverses,
        string name) =>
        Taken(owner, inverses).Contains(name) ||
        navigations.Exists(n => string.Equals(n.Name, name, StringComparison.Ordinal)) ||
        (reverses.TryGetValue(owner.FullyQualifiedName, out var pointing) &&
         pointing.Exists(r => string.Equals(r.Name, name, StringComparison.Ordinal)));

    // `public YardRead? Yard => …`: a getter over the navigations it is read through, which EF Core maps nothing for.
    private static void AppendHasOne(StringBuilder s, List<HasOneNavigation>? navigations)
    {
        foreach (var hasOne in navigations ?? [])
        {
            s.Append("    /// <summary>The one <see cref=\"").Append(hasOne.TargetReadType).Append("\" /> of this row");
            s.AppendLine(hasOne.Path is null ? " (RASK302: no path).</summary>" : ", read through " + Escaped(hasOne.Path) + ".</summary>");
            s.Append("    public ").Append(hasOne.TargetReadType).Append("? ").Append(hasOne.Name).Append(" => ")
                .Append(hasOne.Read is null ? "null" : hasOne.Read(string.Empty)).AppendLine(";");
            s.AppendLine();
        }
    }

    // What a query reads each as, and what an Include of it loads, handed to Rask.Data as the assembly loads.
    private static void AppendHasOnePaths(StringBuilder s, ReadShape shape, List<HasOneNavigation>? navigations)
    {
        var declared = (navigations ?? []).Where(static h => h.Read is not null).ToList();
        if (declared.Count == 0)
        {
            return;
        }

        s.AppendLine();
        s.Append("file static class __").Append(shape.Name).AppendLine("HasOne");
        s.AppendLine("{");
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.AppendLine("    internal static void Register()");
        s.AppendLine("    {");
        foreach (var hasOne in declared)
        {
            s.Append("        global::Rask.Data.HasOnePaths.Declare<").Append(shape.FullyQualifiedName).Append(", ").Append(hasOne.TargetReadType)
                .Append(">(").Append(CodeText.Literal(hasOne.Name)).Append(", row => ").Append(hasOne.Read!("row.")).Append(", ")
                .Append(CodeText.Literal(hasOne.Include!)).AppendLine(");");
        }

        s.AppendLine("    }");
        s.AppendLine("}");
    }

    private static string Escaped(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    // One way to the target: how it reads, what it is read as (given the row's prefix: "row." or none), and the include
    // path that loads it — the latter two null when the owner's face has no collection to read it through.
    private sealed record HasOnePath(string Description, Func<string, string>? Read, string? Include);

    // A face's HasOne once its path is found — Path, Read and Include null when none was (RASK302 said so).
    private sealed record HasOneNavigation(
        string Name, string TargetReadType, string? Path, Func<string, string>? Read, string? Include);
}
