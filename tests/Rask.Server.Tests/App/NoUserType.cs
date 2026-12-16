using Rask.Auth;

namespace Rask.Server.Tests.App;

/// <summary>
///     An app that declares no user (<c>User : UserAggregate&lt;Guid&gt;</c>), until disposed. <see cref="AuthUser" /> is process-wide and
///     this assembly declares <see cref="TestUser" />, so the state is arranged rather than found, and put back after.
/// </summary>
internal sealed class NoUserType : IDisposable
{
    private readonly Type? _declared = AuthUser.Type;

    public NoUserType() => AuthUser.Reset();

    public void Dispose()
    {
        if (_declared is not null)
        {
            typeof(AuthUser).GetMethod(nameof(AuthUser.Use), genericParameterCount: 2, Type.EmptyTypes)!
                .MakeGenericMethod(_declared, typeof(Guid))
                .Invoke(null, null);
        }
    }
}
