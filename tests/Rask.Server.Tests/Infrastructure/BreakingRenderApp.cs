using Rask.Core;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.Tests.Infrastructure;

/// <summary>
///     A page one of whose parts throws as it renders once a click asks it to, with a secret in the exception and in
///     its cause — a render fault reached in the session, unlike <see cref="ThrowingOnRenderApp" />, which faults on
///     the first request.
/// </summary>
public sealed partial class BreakingRenderApp : Component
{
    private bool _breaks;

    protected override Component? HeadAssets => Markup.Title["breaking-render"];

    protected override Component? Render() =>
        Main[
            Button.Id("break").OnClick(() => _breaks = true)["Break"],
            Broken()
        ];

    private Component? Broken()
    {
        if (!_breaks)
        {
            return null;
        }

        throw new InvalidOperationException(
            "Login failed for user 'sa' with password 'hunter2'.", new TimeoutException("db.internal:1433"));
    }
}
