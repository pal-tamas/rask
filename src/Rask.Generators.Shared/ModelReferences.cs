using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>A <c>BelongsToMany&lt;X&gt;</c> an aggregate declares: carried as the list of ids it holds, under its own name.</summary>
/// <param name="property">The property.</param>
/// <param name="target">What it refers to.</param>
/// <param name="key">The id of what it refers to.</param>
internal sealed class ModelReferences(IPropertySymbol property, INamedTypeSymbol target, ITypeSymbol key)
{
    /// <summary>The property.</summary>
    public IPropertySymbol Property { get; } = property;

    /// <summary>What it refers to.</summary>
    public INamedTypeSymbol Target { get; } = target;

    /// <summary>The id of what it refers to.</summary>
    public ITypeSymbol Key { get; } = key;
}
