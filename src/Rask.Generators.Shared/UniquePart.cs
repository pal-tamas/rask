using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>One type argument read: its kind, and the type it names (the condition's entity for a condition).</summary>
internal readonly record struct UniquePart(UniquePartKind Kind, INamedTypeSymbol? Type);
