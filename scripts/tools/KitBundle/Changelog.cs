namespace KitBundle;

/// <summary>
///     Notes an unattended engine growth in <c>CHANGELOG.md</c>: a bullet at the end of <c>[Unreleased]</c>'s
///     <c>### Changed</c>, the section added when it has none.
/// </summary>
internal static class Changelog
{
    internal static void Note(string bullet)
    {
        var path = Path.Combine(Repository.Root, "CHANGELOG.md");
        var lines = File.ReadAllText(path).TrimEnd('\n').Split('\n').ToList();
        var unreleased = lines.IndexOf("## [Unreleased]");
        if (unreleased < 0)
        {
            throw new KitBundleException($"{path} has no '## [Unreleased]' section");
        }

        var end = lines.FindIndex(unreleased + 1, IsVersion);
        end = end < 0 ? lines.Count : end;
        var changed = lines.FindIndex(unreleased + 1, end - unreleased - 1, l => l == "### Changed");
        if (changed < 0)
        {
            lines.InsertRange(end, ["### Changed", bullet, ""]);
        }
        else
        {
            var next = lines.FindIndex(changed + 1, end - changed - 1, l => l.StartsWith("### ", StringComparison.Ordinal));
            var at = next < 0 ? end : next;
            while (at > changed + 1 && lines[at - 1].Length == 0)
            {
                at--;
            }

            lines.Insert(at, bullet);
        }

        File.WriteAllText(path, string.Join('\n', lines) + "\n");
    }

    private static bool IsVersion(string line) => line.StartsWith("## ", StringComparison.Ordinal);
}
