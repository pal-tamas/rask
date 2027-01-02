using System.Text.Json;

namespace Rask.Data;

/// <summary>How a <see cref="Changes{TAggregate}" /> read back from the outbox reads an old value: as the outbox wrote it.</summary>
internal static class ChangesJson
{
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
