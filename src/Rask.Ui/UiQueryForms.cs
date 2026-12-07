using System.Diagnostics.CodeAnalysis;
using Rask.Core.Live;

namespace Rask;

/// <summary>Where <c>Ui.Form.Of(query)</c> comes from.</summary>
public static class UiQueryForms
{
    /// <summary>
    ///     A form over what <paramref name="query" /> reads, editing a working copy of it:
    ///     <c>Ui.Form.Of(Company_).OnSubmit(r =&gt; Company.Update(Id, r))[r =&gt; […]]</c>.
    /// </summary>
    /// <typeparam name="T">What the query reads.</typeparam>
    /// <param name="form">The kit's <c>Ui.Form</c>.</param>
    /// <param name="query">The query the form's copy is taken from.</param>
    /// <returns>The form; its content goes in its indexer.</returns>
    public static UiQueryForm<T> Of<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(
        this HTMLFormElement<object> form, Query<T> query)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(query);
        var holder = LiveRenderContext.RenderOwner(out _) is { } rendering and not Element ? rendering : null;
#pragma warning disable RASK014 // filed at its place in the walk as a chain entry is: see UiAggregateEditors.Of
        var made = LiveRenderContext.Walking is { } context
            ? context.GetOrCreateEntry(static _ => new UiQueryForm<T>(), static (_, _) => { }, 0UL, hasLifecycle: true,
                copy: static (_, _, _) => { })
            : new UiQueryForm<T>();
#pragma warning restore RASK014
        made.Wire(query, holder);
        return made;
    }
}
