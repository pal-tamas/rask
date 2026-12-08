using System.Diagnostics.CodeAnalysis;
using Rask.Core.Live;

namespace Rask;

/// <summary>Where <c>Ui.Form</c> starts: <c>.Model(…)</c>, over a request the page holds or a query that reads one.</summary>
[SuppressMessage("Performance", "CA1815", Justification = "A step of a chain, never compared.")]
[SuppressMessage("Performance", "CA1822", Justification = "Instance steps: `Ui.Form.Model(…)` is called on the start.")]
[SuppressMessage("Major Code Smell", "S2325", Justification = "Instance steps: `Ui.Form.Model(…)` is called on the start.")]
public readonly struct UiFormStart
{
    /// <summary>
    ///     A form over <paramref name="model" />, a request the page holds — <c>Company.CreateRequest Model = new();</c> —
    ///     its fields bound to its members: <c>Ui.Form.Model(Model).OnSubmit(r =&gt; Company.Create(r))[r =&gt; […]]</c>.
    /// </summary>
    /// <typeparam name="T">The model's type.</typeparam>
    /// <param name="model">The model the form edits.</param>
    /// <returns>The form; its content goes in its indexer.</returns>
    public UiForm<T> Model<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(T model)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(model);
        var form = Made<T>();
        form.Over(model, null);
        return form;
    }

    /// <summary>
    ///     A form over what <paramref name="query" /> reads — <c>Query(() =&gt; Company.UpdateRequest.Of(Id))</c> — editing
    ///     a working copy of it: skeleton rows while it loads, a re-read taken in silently while the copy is untouched, and
    ///     the reader's input kept under "Someone changed this meanwhile." with a reload once it is not.
    /// </summary>
    /// <typeparam name="T">What the query reads.</typeparam>
    /// <param name="query">The query the copy is taken from.</param>
    /// <returns>The form; its content goes in its indexer.</returns>
    public UiForm<T> Model<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(Query<T> query)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(query);
        var form = Made<T>();
        form.Over(null, query);
        return form;
    }

    // Filed at its place in the walk as a chain entry is — see UiAggregateEditors.Of — so the Core form it draws, and its
    // working copy, keep their place across renders.
    private static UiForm<T> Made<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>()
        where T : class
    {
#pragma warning disable RASK014
        return LiveRenderContext.Walking is { } context
            ? context.GetOrCreateEntry(static _ => new UiForm<T>(), static (_, _) => { }, 0UL, hasLifecycle: true,
                copy: static (_, _, _) => { })
            : new UiForm<T>();
#pragma warning restore RASK014
    }
}
