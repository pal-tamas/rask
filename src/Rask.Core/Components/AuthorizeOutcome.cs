namespace Rask.Core.Components;

/// <summary>The outcomes of an <see cref="Authorize" /> gate that have a slot of their own.</summary>
internal enum AuthorizeOutcome
{
    /// <summary>An anonymous visitor the rule refuses.</summary>
    NotSignedIn,

    /// <summary>A signed-in user the rule refuses.</summary>
    Forbidden,

    /// <summary>The user provider is loading, or a policy is being asked.</summary>
    Checking,
}
