using Microsoft.AspNetCore.Http;

namespace Rask.Api;

// What makes an address an API, and an outside one. A path with an `api` segment is an API — /api/orders,
// /external/api/eszaf/wells, /v2/api/x — and one under /external/ is open to callers outside the app.
internal static class ApiAddress
{
    internal const string Segment = "api";
    internal const string External = "external";

    internal static bool IsApi(PathString path)
    {
        var value = path.Value.AsSpan();
        foreach (var range in value.Split('/'))
        {
            if (value[range].Equals(Segment, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool IsExternal(PathString path) =>
        IsApi(path) && path.StartsWithSegments("/" + External, StringComparison.OrdinalIgnoreCase);
}
