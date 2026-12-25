namespace Rask.Core.Querying;

/// <summary>
///     Whose a shared result is: one database's tenant's, read in one culture — a read orders and formats text in the
///     session's. The database is part of it: two apps in one process each have a tenant 2, and neither is the other's.
/// </summary>
/// <param name="Database">The identity of the database the read ran against (Rask.Data's read identity), or null.</param>
/// <param name="Tenant">The tenant the read ran in.</param>
/// <param name="Culture">The culture it formatted and compared in.</param>
/// <param name="UICulture">The culture it chose its texts in.</param>
internal readonly record struct SharedKey(object? Database, Guid Tenant, string Culture, string UICulture);
