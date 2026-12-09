using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Rask.Testing;

/// <summary>
///     The services a test hands <c>Rendered.Visit(url, services)</c>, with what <c>AddAuthorizationCore()</c> registers
///     beside them: the route guard asks every <c>[Authorize]</c> page and layout for its policy and applies it, and a
///     test handing in its own fakes should not have to register ASP.NET's defaults by hand. What the services hold
///     themselves — an app's own policies and handlers — answers first.
/// </summary>
internal sealed class AuthorizingServices(IServiceProvider services) : IServiceProvider
{
    private static readonly IOptions<AuthorizationOptions> Settings = Options.Create(new AuthorizationOptions());
    private static readonly DefaultAuthorizationPolicyProvider Policies = new(Settings);

    private static readonly DefaultAuthorizationService Authorization = new(
        Policies,
        new DefaultAuthorizationHandlerProvider([new PassThroughAuthorizationHandler(Settings)]),
        NullLogger<DefaultAuthorizationService>.Instance,
        new DefaultAuthorizationHandlerContextFactory(),
        new DefaultAuthorizationEvaluator(),
        Settings);

    /// <summary><paramref name="services" />, answering for authorization where they do not.</summary>
    public static IServiceProvider? Over(IServiceProvider? services) =>
        services is null ||
        (services.GetService(typeof(IAuthorizationPolicyProvider)) is not null && services.GetService(typeof(IAuthorizationService)) is not null)
            ? services
            : new AuthorizingServices(services);

    /// <inheritdoc />
    public object? GetService(Type serviceType) =>
        services.GetService(serviceType) ?? serviceType switch
        {
            _ when serviceType == typeof(IAuthorizationPolicyProvider) => Policies,
            _ when serviceType == typeof(IAuthorizationService) => Authorization,
            _ => null,
        };
}
