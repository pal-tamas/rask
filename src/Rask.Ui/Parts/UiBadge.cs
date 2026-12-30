namespace Rask;

/// <summary>A word or a number that marks something: a status, a count, a category.</summary>
/// <remarks>
///     <para><b>With Icon</b></para>
///     <para>Before the words or after them: the badge spaces an icon by where it stands.</para>
///     <para><b>Link</b></para>
///     <para>With an address it is a link. <c>Ui.Badge.Href("/orders")["3 open orders"]</c></para>
/// </remarks>
public sealed partial class UiBadge
{
    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria) => UiDrawing.Space(Children);
}
