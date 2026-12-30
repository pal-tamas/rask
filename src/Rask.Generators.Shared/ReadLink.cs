namespace Rask.Generators.Shared;

/// <summary>A <c>BelongsToMany&lt;X&gt;</c> of an entity, which its read face carries as the rows it refers to.</summary>
/// <param name="Name">The collection's name: <c>Lamps</c>.</param>
/// <param name="TargetTypeName">What it refers to: <c>global::Shop.Lamp</c>.</param>
internal sealed record ReadLink(string Name, string TargetTypeName);
