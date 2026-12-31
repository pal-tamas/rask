namespace Rask.Site.Kit;

/// <summary>One message of an example's chat.</summary>
internal sealed record ChatLine(string Id, bool IsUser, string Text);
