using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Rask.Background;

/// <summary>
///     Tells <see cref="IOptionsMonitor{TOptions}" /> when <c>Rask:Jobs</c> changes, so the options a prune reads at each run
///     are rebuilt from the edited configuration. The processor's own options stay the ones it started with.
/// </summary>
/// <param name="configuration">The app's configuration, or <see langword="null" /> in a host that has none.</param>
internal sealed class JobsOptionsReload(IConfiguration? configuration) : IOptionsChangeTokenSource<JobsOptions>
{
    public string Name => Options.DefaultName;

    public IChangeToken GetChangeToken() =>
        configuration?.GetSection("Rask:Jobs").GetReloadToken() ?? new CancellationChangeToken(CancellationToken.None);
}
