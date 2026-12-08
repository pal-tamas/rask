namespace Rask.Api;

/// <summary>
///     Configures how a Rask app hosts its HTTP endpoints.
/// </summary>
public sealed class ApiOptions
{
    /// <summary>
    ///     Whether an unmatched request under an API root (<c>/api</c>, <c>/external/api</c>, and the root of every
    ///     <see cref="Api" /> class) answers 404 with a problem document rather than falling through to the app. On by
    ///     default.
    /// </summary>
    public bool NotFound { get; set; } = true;

    /// <summary>
    ///     Whether <c>MapRaskApi</c> maps MVC controllers. Off by default: an app's API is its <see cref="Api" /> classes.
    ///     Turn it on for an app that keeps controllers.
    /// </summary>
    public bool Controllers { get; set; }
}
