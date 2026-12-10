using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     What makes a property unique or exclusive: the value object saying <c>IUnique&lt;…&gt;</c> (<c>IExclusive&lt;…&gt;</c>), the
///     type arguments naming the rest of the key, and the entity its <c>IUniqueWhen&lt;TEntity&gt;</c> condition is over.
/// </summary>
internal sealed record UniqueUse(INamedTypeSymbol Declared, ImmutableArray<ITypeSymbol> Scope, INamedTypeSymbol? When);
