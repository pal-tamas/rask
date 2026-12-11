namespace Rask.Core.Querying;

/// <summary>
///     Whose a shared result is: one tenant's, read in one culture — a read orders and formats text in the session's.
/// </summary>
/// <param name="Tenant">The tenant the read ran in.</param>
/// <param name="Culture">The culture it formatted and compared in.</param>
/// <param name="UICulture">The culture it chose its texts in.</param>
internal readonly record struct SharedKey(Guid Tenant, string Culture, string UICulture);
