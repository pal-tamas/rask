using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>The entities a question reads: those behind every read face in it, the rows it asks for, what they lead to and what it is filtered by.</summary>
internal sealed class TablesRead : ExpressionVisitor
{
    private readonly HashSet<Type> _found = [];

    private TablesRead()
    {
    }

    internal static IReadOnlyList<Type> Of(params ReadOnlySpan<Expression?> parts)
    {
        var read = new TablesRead();
        foreach (var part in parts)
        {
            read.Visit(part);
        }

        return [.. read._found];
    }

    /// <inheritdoc />
    public override Expression? Visit(Expression? node)
    {
        if (node is not null)
        {
            Note(node.Type);
        }

        return base.Visit(node);
    }

    private void Note(Type type)
    {
        // A save names the entity, not the face it is read by.
        if (ReadModelRegistry.MappingOf(type) is { } mapping)
        {
            _found.Add(mapping.WriteType);
        }

        foreach (var of in type.GenericTypeArguments)
        {
            Note(of);
        }
    }
}
