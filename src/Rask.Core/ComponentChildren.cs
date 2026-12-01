using System.Runtime.CompilerServices;

namespace Rask.Core;

/// <summary>
///     A component's children, given with the indexer — <c>Div.Class("panel")[Span["hi"], "text"]</c> — handing back
///     the component it was called on, so a step can follow it: <c>Ui.EditorDialog[form].Delete(…)</c>.
/// </summary>
/// <remarks>
///     <para>
///         C# 15 extension indexers, generic over the receiver, so every component gets them with its own type and none
///         re-declares them. A component whose children mean more than children (<see cref="Components.Cached" />,
///         <see cref="Components.Lazy" />) declares its own instance indexer, which wins over these.
///     </para>
///     <para>
///         [OverloadResolutionPriority] is load-bearing, not tuning. <c>string</c> implements <c>IEnumerable</c>, so
///         without it the <c>params object?[]</c> overload — applicable in NORMAL form, which beats the typed one's
///         EXPANDED form — would capture <c>Div["hi"]</c> and render one child per character. The priority keeps every
///         call site that the typed overloads can serve on the typed path, so the loose overload is reached only when
///         nothing else binds.
///     </para>
/// </remarks>
public static class ComponentChildren
{
    extension<T>(T component) where T : Component
    {
        /// <summary>The children, as a literal list of components and text: <c>Div["Hello, ", B[name]]</c>.</summary>
        /// <param name="children">The children.</param>
        [OverloadResolutionPriority(1)]
        public T this[params Component?[] children]
        {
            get
            {
                ArgumentNullException.ThrowIfNull(component);
                component.Give(children);
                return component;
            }
        }

        /// <summary>The children, as one sequence: a <c>List&lt;Component&gt;</c> or a projection, <c>Ul[rows.Select(r =&gt; Li[r.Name])]</c>.</summary>
        /// <param name="children">The children.</param>
        [OverloadResolutionPriority(1)]
        public T this[IEnumerable<Component?> children]
        {
            get
            {
                ArgumentNullException.ThrowIfNull(component);
                ArgumentNullException.ThrowIfNull(children);
                component.Give(children);
                return component;
            }
        }

        /// <summary>
        ///     Children that a typed list cannot express: a projection of chains, or literals and a projection mixed in
        ///     one list — <c>Div["Showing ", rows.Select(r =&gt; Row.For(r)), " of ", total]</c>.
        /// </summary>
        /// <remarks>
        ///     A spread element (<c>..</c>) is only grammar inside a collection expression, never in an argument list,
        ///     so flattening is what lets a projection sit beside literal children. What this overload gives up is the
        ///     compile error on an element that cannot be a child; it throws while rendering instead, naming the type.
        /// </remarks>
        /// <param name="children">The children; a nested sequence is flattened.</param>
        public T this[params object?[] children]
        {
            get
            {
                ArgumentNullException.ThrowIfNull(component);
                component.GiveFlattened(children);
                return component;
            }
        }
    }
}
