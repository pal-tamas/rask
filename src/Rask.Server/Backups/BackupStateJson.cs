using System.Text.Json.Serialization;

namespace Rask.Backups;

/// <summary>The schedule's state file, read and written without reflection.</summary>
[JsonSerializable(typeof(BackupState))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
internal sealed partial class BackupStateJson : JsonSerializerContext;
