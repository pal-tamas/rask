using Microsoft.Extensions.Options;

namespace Rask.Caching;

/// <summary>
/// Checks <see cref="CacheOptions"/> once <c>Rask:Cache</c> and the callback have applied — at host start, so a
/// bad value fails fast, naming its key, rather than tearing down the host later.
/// </summary>
internal sealed class CacheOptionsValidator : IValidateOptions<CacheOptions>
{
    public ValidateOptionsResult Validate(string? name, CacheOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        if (options.DefaultSlidingExpiration is { } sliding && sliding <= TimeSpan.Zero)
        {
            failures.Add("Rask:Cache:DefaultSlidingExpiration must be positive when set.");
        }

        if (options.DefaultLifetime <= TimeSpan.Zero)
        {
            failures.Add("Rask:Cache:DefaultLifetime must be positive; keep an entry for good with .Forever().");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
