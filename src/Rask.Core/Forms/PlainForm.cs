using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Rask.Core.Live;
using Rask.Core.Routing;

namespace Rask.Core.Forms;

/// <summary>
///     What a form with no model of its own — the kit's <c>Ui.Form</c> — stands on: one per component that draws it. The
///     fields bind the requests the component holds (<c>Company.CreateRequest R = new();</c>), and its submit is the
///     visible call that hands one to its entry: <c>Ui.Form.OnSubmit(() =&gt; Company.Create(R))[…]</c>.
/// </summary>
/// <remarks>
///     Every request the component holds in a field of its own — and its rows — answers to the form's one
///     <see cref="EditContext" />, so a refusal of the entry is placed under the field bound to the member it names
///     (case aside: <c>Parts[1].Quantity</c> under that row's control), whatever else is said at the form.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class PlainForm
{
    private static readonly ConditionalWeakTable<Component, PlainForm> Owned = [];

    private static readonly ConcurrentDictionary<Type, FieldInfo[]> RequestFields = new();

    private readonly Component? _owner;

    private PlainForm(Component? owner) => _owner = owner;

    /// <summary>The form of the component rendering now: the same one on every render of it.</summary>
    /// <returns>The component's form, or one of its own outside a render.</returns>
    public static PlainForm Current() =>
        LiveRenderContext.RenderOwner(out _) is { } rendering and not Element
            ? Owned.GetValue(rendering, static owner => new PlainForm(owner))
            : new PlainForm(null);

    // A submit the entry took: a page opened over a list (a Flyout) goes back to it.
    internal void Submitted()
    {
        if (_owner is IOverPage over)
        {
            over.Close();
        }
    }

    // The requests the component holds now, each a root its fields' paths are told from.
    internal IEnumerable<object> Requests()
    {
        if (_owner is null)
        {
            yield break;
        }

        foreach (var field in FieldsOf(_owner.GetType()))
        {
            if (field.GetValue(_owner) is IUnsetMembers request)
            {
                yield return request;
            }
        }
    }

    // A component's instance fields that may hold a request, its base types' included, up to Component.
    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "The component's own fields, which its Render reads and so keeps; a request type keeps its properties through the DynamicDependency its generated registration declares.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "As above: the fields of the component's own type.")]
    private static FieldInfo[] FieldsOf(Type type) =>
        RequestFields.GetOrAdd(type, static type =>
        {
            var found = new List<FieldInfo>();
            for (var at = type; at is not null && at != typeof(Component); at = at.BaseType)
            {
                found.AddRange(at.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(static f => typeof(IUnsetMembers).IsAssignableFrom(f.FieldType)));
            }

            return [.. found];
        });
}
