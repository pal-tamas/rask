namespace Rask.Generators.Shared;

/// <summary>What a <c>Unique&lt;T, …&gt;</c> type argument makes of the key.</summary>
internal enum UniquePartKind
{
    /// <summary>None Rask reads.</summary>
    Unknown,

    /// <summary>The tenant column.</summary>
    Tenant,

    /// <summary>An aggregate the row names — its parent, or a reference.</summary>
    Aggregate,

    /// <summary>A <c>UniqueWhen&lt;T&gt;</c> condition.</summary>
    Condition,
}
