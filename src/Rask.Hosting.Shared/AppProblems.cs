using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Hosting.Shared;

// A problem answer (RFC 9457) the host writes — a refusal an endpoint threw, the inside-API 404 — asked of the app's own
// writers first. ASP.NET asks its IProblemDetailsWriters in registration order, and AddRask registers ASP.NET's default
// writer before an app's own, so left to ASP.NET the default one would always win. Here: the app's IProblemDetailsService
// when it replaced ASP.NET's; else the first of the app's own writers whose CanWrite says yes; else ASP.NET's service.
internal static class AppProblems
{
    /// <summary>
    ///     Writes <paramref name="asked" /> through the app's writer, else — when <paramref name="aspNetToo" /> — ASP.NET's;
    ///     false when none would.
    /// </summary>
    internal static async ValueTask<bool> TryWrite(ProblemDetailsContext asked, bool aspNetToo = true)
    {
        var services = asked.HttpContext.RequestServices;
        var service = services.GetService<IProblemDetailsService>();
        if (service is not null && !IsAspNet(service.GetType()))
        {
            return await service.TryWriteAsync(asked).ConfigureAwait(false);
        }

        if (services.GetServices<IProblemDetailsWriter>().FirstOrDefault(writer => !IsAspNet(writer.GetType()) && writer.CanWrite(asked)) is { } own)
        {
            await own.WriteAsync(asked).ConfigureAwait(false);
            return true;
        }

        return aspNetToo && service is not null && await service.TryWriteAsync(asked).ConfigureAwait(false);
    }

    private static bool IsAspNet(Type type) =>
        type.Assembly.GetName().Name?.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal) == true;
}
