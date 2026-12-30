using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Core.Globalization;

namespace Rask.Server.Http;

/// <summary>
///     Begins every request in its own app's language: what an endpoint, a controller or a middleware of the app orders,
///     compares and formats with no culture named follows the app that answers, not the host that started last in the
///     process. A page is then its visitor's (<see cref="HostCulture" />), and a middleware of the app's own that sets a
///     culture still decides for what comes after it.
/// </summary>
internal static class AppCultureRequests
{
    /// <summary>Puts the middleware in front of anything <c>Program.cs</c> adds, once.</summary>
    public static void Register(IServiceCollection services) =>
        services.TryAddEnumerable(ServiceDescriptor.Transient<IStartupFilter, Startup>());

    private sealed class Startup(RaskCultureOptions options) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            var language = RaskCulture.Of(((IAppLanguageSource)options).AppLanguage);
            var formatting = FormattingCulture.Of(language);
            app.Use((context, request) =>
            {
                // Written only where it differs: alone in its process, the app's language is every thread's already.
                if (!ReferenceEquals(CultureInfo.CurrentCulture, formatting))
                {
                    CultureInfo.CurrentCulture = formatting;
                }

                if (!ReferenceEquals(CultureInfo.CurrentUICulture, language))
                {
                    CultureInfo.CurrentUICulture = language;
                }

                return request(context);
            });
            next(app);
        };
    }
}
