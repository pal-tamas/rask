namespace Rask.Core.Tests.AppMarkupParts;

/// <summary>A component in a namespace of its own, so a test elsewhere names its entry bare.</summary>
internal sealed partial class AppMarkupChip : Component
{
    public new string? Text { get; set; }

    protected override Component? Render() => Em[Text ?? ""];
}

/// <summary>An own component named after a tag (<c>&lt;kbd&gt;</c>): the app's Markup gives the name to it.</summary>
internal sealed partial class Kbd : Component
{
    protected override Component? Render() => Span["kbd"];
}
