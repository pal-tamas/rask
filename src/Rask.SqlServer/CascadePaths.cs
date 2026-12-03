using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.SqlServer;

/// <summary>
///     Refuses, as the model is validated, a model whose deletes SQL Server would refuse as its migration runs: a table
///     reached from another by two cascading paths, or by a cycle (error 1785, "may cause cycles or multiple cascade
///     paths") — named path by path, where the database would name only the constraint.
/// </summary>
/// <remarks>
///     A cascade is every foreign key whose delete the database acts on — <c>ON DELETE CASCADE</c> or <c>SET NULL</c>: a
///     child's key to its aggregate, and a dependent's reference to the parent holding it in a <c>HasMany</c>. PostgreSQL
///     and SQLite take such a model as it is; only SQL Server refuses it.
/// </remarks>
internal static class CascadePaths
{
    /// <summary>Throws when a table is reached from another by two cascading paths, or cascades back into itself.</summary>
    /// <exception cref="InvalidOperationException">The model holds such paths; the message names both.</exception>
    internal static void Refuse(IModel model)
    {
        var edges = Edges(model);
        foreach (var start in edges.Keys)
        {
            Walk(edges, start, [start], new Dictionary<string, List<string>>(StringComparer.Ordinal) { [start] = [start] });
        }
    }

    // From each table, the tables a delete of its rows acts on — once per foreign key, so two keys to one table are two paths.
    private static Dictionary<string, List<string>> Edges(IModel model)
    {
        var edges = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var key in model.GetEntityTypes().SelectMany(static e => e.GetDeclaredForeignKeys()))
        {
            if (key.DeleteBehavior is not (DeleteBehavior.Cascade or DeleteBehavior.SetNull) ||
                key.PrincipalEntityType.GetSchemaQualifiedTableName() is not { } principal ||
                key.DeclaringEntityType.GetSchemaQualifiedTableName() is not { } dependent ||
                (key.IsOwnership && string.Equals(principal, dependent, StringComparison.Ordinal)))
            {
                continue;
            }

            if (!edges.TryGetValue(principal, out var targets))
            {
                edges[principal] = targets = [];
            }

            targets.Add(dependent);
        }

        return edges;
    }

    private static void Walk(Dictionary<string, List<string>> edges, string table, List<string> path, Dictionary<string, List<string>> reached)
    {
        if (!edges.TryGetValue(table, out var targets))
        {
            return;
        }

        foreach (var target in targets)
        {
            List<string> next = [.. path, target];
            if (path.Contains(target, StringComparer.Ordinal))
            {
                throw new InvalidOperationException(
                    $"SQL Server refuses this model's deletes (error 1785): deleting a row of {target} cascades back into it — " +
                    $"{Said(next)}. Make one of these references NoAction (b.Reference(x => x.Parent).OnDelete(DeleteBehavior.NoAction)), " +
                    "or stop holding these rows as a HasMany of dependents.");
            }

            if (reached.TryGetValue(target, out var first))
            {
                throw new InvalidOperationException(
                    $"SQL Server refuses this model's deletes (error 1785): deleting a row of {path[0]} reaches {target} by two " +
                    $"cascading paths — {Said(first)} and {Said(next)}. Keep one: make a reference on the other NoAction " +
                    "(b.Reference(x => x.Parent).OnDelete(DeleteBehavior.NoAction)), or hold the rows as the dependents of one parent only.");
            }

            reached[target] = next;
            Walk(edges, target, next, reached);
        }
    }

    private static string Said(List<string> path) => string.Join(" → ", path);
}
