using System.ComponentModel;

namespace Rask.Data;

/// <summary>
///     Framework plumbing: what <see cref="TenantAggregate{TKey}" /> implements, so the build and the runtime find the app's
///     tenant. An app derives from <see cref="TenantAggregate{TKey}" /> and never names this (RASK351 says so).
/// </summary>
/// <remarks>Public only because the code generated into an app's assembly names it.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ITenant;
