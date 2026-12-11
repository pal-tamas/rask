using System.Text.Json.Nodes;

namespace KitBundle;

/// <summary>
///     How many bytes an engine's bundle may grow by in one follow and still land unattended: the owner's
///     <c>maxGrowthBytes</c> on the engine's follower in <c>scripts/upstream/followers.json</c>. Absent, it is 0 — any
///     growth waits for the owner.
/// </summary>
internal static class GrowthBudget
{
    internal static long For(Engine engine)
    {
        var registry = Path.Combine(Repository.Root, "scripts", "upstream", "followers.json");
        var run = $"scripts/tools/KitBundle/follow.sh {engine.Name}";
        var followers = JsonNode.Parse(File.ReadAllText(registry))?["followers"] as JsonArray ?? new JsonArray();
        var follower = followers.FirstOrDefault(f => string.Equals((string?)f?["run"], run, StringComparison.Ordinal));
        var budget = follower?["maxGrowthBytes"]?.GetValue<long>() ?? 0;
        return budget >= 0
            ? budget
            : throw new KitBundleException($"{registry}: maxGrowthBytes of '{run}' is {budget}, not a number of bytes");
    }
}
