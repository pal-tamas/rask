namespace Rask.UiTests.Components;

/// <summary>The tests over <see cref="Crew" />'s static <c>Opened</c> and its one store: they run one at a time.</summary>
[CollectionDefinition(Name)]
public sealed class AggregateEditorCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "aggregate-editor";
}
