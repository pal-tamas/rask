namespace Rask.Core;

/// <summary>
///     A component that takes what any element takes, and is drawn by its <c>Render()</c>: at the call site it has every step a <c>Div</c> has, and
///     <see cref="Props" /> hands what was said there on to the element that stands for it.
/// </summary>
/// <example>
///     <code><![CDATA[
/// public sealed partial class UiCardTitle : ComponentProps
/// {
///     protected override Component? Render() =>
///         Div.Data("slot", "card-title").Class(Cn("text-base font-medium", Class)).With(Props)[Children];
/// }
///     ]]></code>
/// </example>
public abstract partial class ComponentProps : Element
{
    /// <inheritdoc />
    protected sealed override string? TagName => null;

    /// <summary>What the call site said of it, for <see cref="ComponentPropsSteps.With{T}" />.</summary>
    protected ComponentProps Props => this;

    /// <summary>What is written in it; none where nothing is.</summary>
    protected new IEnumerable<Component?> Children => base.Children ?? [];
}

/// <summary>The step that hands a component's own steps on to an element it draws.</summary>
public static class ComponentPropsSteps
{
    /// <summary>
    ///     Everything <paramref name="props" /> was told at its call site: it wins over what the element says already, and its <c>data-*</c> and
    ///     <c>aria-*</c> stand beside the element's own. Its class only where the element has none: a class is joined by the one who draws it.
    /// </summary>
    public static T With<T>(this T element, ComponentProps props)
        where T : Element
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(props);
        element.TakeSaid(props);
        return element;
    }
}
