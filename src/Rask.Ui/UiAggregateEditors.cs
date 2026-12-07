using System.Diagnostics.CodeAnalysis;
using Rask.Core.Live;

namespace Rask;

/// <summary>Makes an aggregate's editor for its generated <c>Editor(…)</c>. Not an API to write against.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public static class UiAggregateEditors
{
    /// <summary>The editor, kept across renders where it stands, as a chain entry is.</summary>
    /// <typeparam name="TAggregate">The aggregate edited.</typeparam>
    /// <typeparam name="TId">Its id.</typeparam>
    /// <typeparam name="TInput">The model its create and update share.</typeparam>
    /// <param name="wiring">What the generated code hands it.</param>
    /// <returns>The editor; its fields go in its indexer.</returns>
    public static UiAggregateEditor<TAggregate, TId, TInput> Of<TAggregate, TId,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInput>(
        UiAggregateEditorWiring<TAggregate, TId, TInput> wiring)
        where TAggregate : class
        where TId : notnull
        where TInput : class
    {
        ArgumentNullException.ThrowIfNull(wiring);
        var editor = LiveRenderContext.Walking is { } context
            ? context.GetOrCreateEntry(
                static _ => new UiAggregateEditor<TAggregate, TId, TInput>(), static (_, _) => { }, 0UL, hasLifecycle: true,
                copy: static (_, _, _) => { })
            : new UiAggregateEditor<TAggregate, TId, TInput>();
        editor.Wire(wiring);
        return editor;
    }
}
