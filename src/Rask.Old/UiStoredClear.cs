using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using static Rask.Markup;

namespace Rask.Old;

/// <summary>
///     Flux's clearable × for a field whose stored value may be taken away on save — an operation's nullable
///     <c>Secret</c>, <c>Attachment</c> or <c>Change&lt;T?&gt;</c>: drawn inside the field while a value is stored, and once
///     clicked "Cleared on save" with an Undo in its place.
/// </summary>
/// <remarks>
///     <para>
///         The field never holds the stored value, so Flux's own clear (shown while the box holds text) cannot say it is
///         there: the model says so (<c>{Property}Stored</c>), and what the × does is the model's too — its
///         <c>{Property}Cleared</c>, bound to a visually hidden checkbox both the × and the Undo are labels of. So the clear
///         is a form change like any other: it is applied on save, a form that asks before it is left counts it, and a
///         save over a version read before is refused as any other is.
///     </para>
///     <para>
///         The × is the 32px subtle button Flux draws inside an input (<see cref="UiInputLook.Action" />), its X mark the
///         one Flux's clearable input shows.
///     </para>
/// </remarks>
internal sealed class UiStoredClear
{
    private const string Note = "mt-2 flex items-center gap-2 text-sm text-zinc-500 dark:text-zinc-400";

    private const string Undo =
        "font-medium underline underline-offset-[6px] hover:decoration-current cursor-pointer text-zinc-800 decoration-zinc-800/20 "
        + "dark:text-white dark:decoration-white/20";

    private readonly Expression<Func<bool>> _cleared;
    private readonly string _id;

    private UiStoredClear(Expression<Func<bool>> cleared, bool isCleared, string id) => (_cleared, IsCleared, _id) = (cleared, isCleared, id);

    /// <summary>Whether the × was clicked: the field is drawn disabled, and the note says it is cleared on save.</summary>
    internal bool IsCleared { get; }

    /// <summary>
    ///     The × of the field <paramref name="bind" /> reaches, or null: none for a value that is only kept or set, and none
    ///     while nothing is stored.
    /// </summary>
    internal static UiStoredClear? Of(LambdaExpression? bind, string controlId)
    {
        if (bind is null)
        {
            return null;
        }

        var bound = ExpressionAccessor.Parse(bind);
        if (RaskValidation.ClearedByOf(bound) is not { } clearedBy || !Flag(bound.Target, bound.Property.Name + "Stored", absent: true))
        {
            return null;
        }

        var cleared = Expression.Lambda<Func<bool>>(Expression.Property(Expression.Constant(bound.Target), Property(bound.Target, clearedBy)));
        return new UiStoredClear(cleared, Flag(bound.Target, clearedBy, absent: false), controlId + "-clear");
    }

    /// <summary>The × inside the field, with the checkbox it is a label of: what a box draws at its end.</summary>
    internal Component Clear() =>
        Span.Class("contents")[
            Box(),
            Markup.Label.For(_id).Class(UiInputLook.Action, "cursor-pointer").Attributes(("aria-hidden", "true"), ("data-ui-stored-clear", ""))[
                Ui.Icon.Name(Ui.IconName.XMark).Mini
            ]
        ];

    /// <summary>"Cleared on save" and the Undo, under the field the × was clicked in.</summary>
    internal Component Cleared() =>
        Div.Class(Note).Attributes(("data-ui-stored-cleared", ""))[
            Box(),
            Span[RaskStrings.Get(RaskString.ClearedOnSave, "Cleared on save")],
            Markup.Label.For(_id).Class(Undo)[RaskStrings.Get(RaskString.ClearUndo, "Undo")]
        ];

    // The model's Cleared, written as the reader clicks: at once, so the field shows what the click did.
    private HTMLInputElement<bool> Box() =>
        Input.Bind(_cleared).Live(true).Id(_id).Class("sr-only")
            .Aria("label", RaskStrings.Get(RaskString.ChangeClear, "Clear"));

    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "GetProperty on the runtime type of a form's model, which the form keeps whole: a model type is " +
                        "DAM-annotated where it enters the form (HTMLFormElement<TModel>), as EditContext reads it.")]
    private static PropertyInfo? Find(object model, string name) =>
        model.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);

    private static PropertyInfo Property(object model, string name) =>
        Find(model, name) is { PropertyType: var type } found && type == typeof(bool)
            ? found
            : throw new InvalidOperationException($"{model.GetType().Name} has no public bool {name}, which its × is registered to.");

    private static bool Flag(object model, string name, bool absent) =>
        Find(model, name) is { } found && found.PropertyType == typeof(bool) ? (bool)found.GetValue(model)! : absent;
}
