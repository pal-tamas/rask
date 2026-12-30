using Rask.Core.Virtualization;

namespace Rask;

/// <summary>shadcn's <c>Select</c> over a member: an enum or a code offers its own values.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiSelect")]
public sealed partial class UiBoundSelect<T> : UiBound<T>
{
    /// <inheritdoc cref="UiSelect.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var options = (Bind is { } bind ? RaskValidation.ShapeOf(ExpressionAccessor.Parse(bind))?.Options : null) ?? EnumOptions.Of(Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
        var held = Current();
        var list = ControlId + "-list";
        var chosen = options.FirstOrDefault(o => Equals(o.Value, held));
        return Div.Data("rask-list", "").Class("ui-no-box")[
            Button.Id(ControlId).Type(Rask.Core.ButtonType.Button).Role("combobox").Disabled(IsLocked).Class(UiLook.SelectTrigger, "ui-select-whole", Class)
                .Style("anchor-name:--" + list).Aria(Pairs.With(Names(), ("haspopup", "listbox"), ("controls", list), ("expanded", "false")))
                .Data(Pairs.Of(("slot", "select-trigger"), ("size", "default"), Pairs.When(chosen is null, "placeholder", "")))
                .Attributes(("popovertarget", list))[
                Span.Class(UiLook.SelectValue).Data("slot", "select-value")[chosen?.Label ?? Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose...")],
                Lucide.ChevronDown.Class(UiLook.SelectTriggerIcon)
            ],
            Div.Id(list).Popover(Rask.Core.Popover.Auto).Role("listbox").TabIndex(-1).Class("ui-popup", UiLook.SelectContent, "ui-popup-list").Style(new PopupScope(list).Hangs("start"))
                .Data(("slot", "select-content"), ("open", ""), ("side", "bottom"), ("rask-place", "bottom start 4 0"), ("rask-lock", ""))[
                options.Select((option, i) => Row.Of(list + "-" + i, option.Label, ReferenceEquals(option, chosen), UiLook.SelectItem, "select-item", () => Commit((T)option.Value))[
                    Row.Words(option.Label, null, ReferenceEquals(option, chosen), UiLook.SelectItemIndicator)])
            ]
        ];
    }
}
