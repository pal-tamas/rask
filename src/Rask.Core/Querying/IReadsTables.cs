namespace Rask.Core.Querying;

/// <summary>A source of rows that says which entities it reads: a save of one of them leaves what it answered old.</summary>
internal interface IReadsTables
{
    /// <summary>The entities, as a save names them.</summary>
    IReadOnlyList<Type> Tables { get; }
}
