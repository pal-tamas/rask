namespace Rask.Generators.Shared;

/// <summary>A <c>HasOne&lt;X&gt;</c> or <c>BelongsToThrough&lt;X, Via&gt;</c> property, before its path is found.</summary>
/// <param name="Name">The property's name — <c>Yard</c>, the read face's navigation too.</param>
/// <param name="TargetTypeName">The entity it reads — <c>global::Haul.Yard</c>.</param>
/// <param name="ViaTypeName">The link it is read through — <c>global::Haul.YardPlace</c> — or null for a direct <c>HasOne</c>.</param>
/// <param name="Settable">Whether it was declared with a setter, which RASK302 refuses: nothing writes it.</param>
internal sealed record ReadHasOne(string Name, string TargetTypeName, string? ViaTypeName, bool Settable);
