namespace Rask.Site;

// Which demo keys exist, asked from outside any component's chain (a guide's markers, the integrity tests).
public static class DemoRegistry
{
    // Whether a demo key is registered (guides referencing an unknown key render a visible warning
    // and fail the registry-integrity unit test).
    public static bool Contains(string key) => Demo.Map.ContainsKey(key);

    // All registered keys — used by the integrity test to assert no demo is orphaned.
    public static IReadOnlyCollection<string> Keys => (IReadOnlyCollection<string>)Demo.Map.Keys;
}
