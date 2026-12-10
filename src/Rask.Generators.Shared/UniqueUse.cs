using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     What makes a property unique: the type that says it (the <c>Unique&lt;…&gt;</c> wrapper, or the value object saying
///     <c>IUnique&lt;…&gt;</c>), the value stored, the type arguments naming the rest of the key, whether the property wraps the
///     value, and the entity the value's <c>IUniqueWhen&lt;TEntity&gt;</c> condition is over.
/// </summary>
internal sealed record UniqueUse(INamedTypeSymbol Declared, ITypeSymbol Value, ImmutableArray<ITypeSymbol> Scope, bool Wrapped, INamedTypeSymbol? When);
