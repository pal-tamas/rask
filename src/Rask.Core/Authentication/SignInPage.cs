using Rask.Core.Routing;

namespace Rask.Core.Authentication;

/// <summary>
///     The address a reader nobody signed in is sent to: what the auth package registers from its options
///     (<c>Rask:Auth:LoginPath</c>), and <c>/login</c> in an app that names none.
/// </summary>
/// <param name="Path">The page's path in the app.</param>
internal sealed record SignInPage(string Path)
{
    /// <summary>Where an app that names no sign-in page has it.</summary>
    public const string DefaultPath = "/login";

    /// <summary>The path the app of <paramref name="services" /> names, with no trailing slash, else <see cref="DefaultPath" />.</summary>
    public static string PathIn(IServiceProvider? services) =>
        services?.GetService(typeof(SignInPage)) is SignInPage named ? ChallengeReturnUrl.PathOf(named.Path) : DefaultPath;
}
