namespace Rask.Old;

/// <summary>
///     What a control provides around the kit controls it draws as its parts, bound to nothing themselves: whether the
///     member it is bound to must be filled, so each part says <c>aria-required</c> as a bound control would.
/// </summary>
/// <param name="Required">Whether the member must be filled.</param>
internal sealed record UiRequiredPart(bool Required)
{
    private static readonly UiRequiredPart Yes = new(true);
    private static readonly UiRequiredPart No = new(false);

    /// <summary>The one value for <paramref name="required" />: nothing is built on a render.</summary>
    /// <param name="required">Whether the member must be filled.</param>
    /// <returns>The value to provide.</returns>
    internal static UiRequiredPart Of(bool required) => required ? Yes : No;

    /// <summary>Whether the control being rendered is a part of one whose member must be filled.</summary>
    /// <returns><see langword="true" /> inside such a control.</returns>
    internal static bool Around() => Context.Get<UiRequiredPart>()?.Required == true;
}
