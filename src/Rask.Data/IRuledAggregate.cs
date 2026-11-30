namespace Rask.Data;

/// <summary>
///     An aggregate whose rules may ask what the save writes of it (<c>IsNew</c>, <c>IsChanged(…)</c>): the save sets
///     <see cref="Asked" /> while its rules run (<see cref="DomainValidation" />), and clears it after.
/// </summary>
internal interface IRuledAggregate
{
    /// <summary>What the save asking its rules writes of it; null outside them.</summary>
    RulesAsked? Asked { get; set; }
}
