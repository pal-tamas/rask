namespace Rask.Server.Tests.App;

/// <summary>
/// The secrets tests, alone: they read the process's <c>SecretKeeping.Default</c>, which every host a test starts sets
/// at start — so one started side by side would hand over its own.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DataProtectionSecretsCollection
{
    public const string Name = "DataProtectionSecrets";
}
