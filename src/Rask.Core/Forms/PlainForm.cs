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
///     A component holding one request — the way it is written — gets a form whose model is that request (see
///     <see cref="Current" />). One holding several gets this: every request it holds, and its rows, answers to the
///     form's one <see cref="EditContext" />, so a refusal of the entry is still placed under the field bound to the
///     member it names, but only the rules its members' controls carry are asked before the submit.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class PlainForm
{
    private static readonly ConditionalWeakTable<Component, PlainForm> Owned = [];

    private static readonly ConcurrentDictionary<Type, FieldInfo[]> RequestFields = new();

    private readonly Component? _owner;

    private PlainForm(Component? owner) => _owner = owner;

    // Which component holds a request a form stands on: the one a taken submit closes, when it is a page over a list.
    private static readonly ConditionalWeakTable<object, Component> Holders = [];

    /// <summary>
    ///     What the form of the component rendering now stands on: the request it holds — so the form is that request's,
    ///     as <c>Form.Model(request)</c> is, every rule of its members and its own validators asked — or, when it holds
    ///     none or several, the component's own <see cref="PlainForm" />, the same one on every render.
    /// </summary>
    /// <returns>The model the form edits.</returns>
    public static object Current()
    {
        if (LiveRenderContext.RenderOwner(out _) is not { } rendering || rendering is Element)
        {
            return new PlainForm(null);
        }

        var form = Owned.GetValue(rendering, static owner => new PlainForm(owner));
        object? only = null;
        foreach (var request in form.Requests())
        {
            if (only is not null)
            {
                return form;
            }

            only = request;
        }

        if (only is null)
        {
            return form;
        }

        Holders.AddOrUpdate(only, rendering);
        return only;
    }

    // The component a form's model belongs to — the page holding the query a Ui.Form.Of(query) reads — for Submitted.
    internal static void Hold(object model, Component holder) => Holders.AddOrUpdate(model, holder);

    // A submit the entry took on a form that stands on `model`: a page over a list (`[Over<T>]`) goes back to it.
    internal static void Submitted(object model)
    {
        Component? holder;
        if (model is PlainForm plain)
        {
            holder = plain._owner;
        }
        else
        {
            Holders.TryGetValue(model, out holder);
        }

        if (holder is not null && OverRoutes.ListOf(holder.GetType()) is not null)
        {
            OverRoutes.Close(holder.GetType());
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
#pragma warning disable S3011 // a component's own private field holds its request (`Company.CreateRequest R = new();`): reading it IS the lookup
                found.AddRange(at.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(static f => typeof(IUnsetMembers).IsAssignableFrom(f.FieldType)));
#pragma warning restore S3011
            }

            return [.. found];
        });
}
