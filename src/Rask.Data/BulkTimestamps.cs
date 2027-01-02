using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>Setters for the audit stamps the writer applies in the interceptor's place.</summary>
internal sealed record BulkTimestamps(Action<object, object?> SetCreatedAt, Action<object, object?> SetUpdatedAt, IReadOnlyProperty Column);
