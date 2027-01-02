using System.Diagnostics.CodeAnalysis;

namespace Rask.Pdf.Tests;

/// <summary>
/// What a test does when this machine lacks a piece it prints with — a browser, a font: it FAILS (owner, 2026-12-21).
/// A missing piece once skipped quietly in CI and a whole suite proved nothing with every check green. Only a developer
/// who says so by name skips it, and only outside CI.
/// </summary>
internal static class MissingPiece
{
    /// <summary>The named opt-out of the tests that print: no Chromium or Google Chrome here.</summary>
    internal const string NoChromium = "RASK_NO_CHROMIUM";

    /// <summary>The named opt-out of the tests that serve a web font: no monospaced TrueType font here.</summary>
    internal const string NoMonospaceFont = "RASK_NO_MONOSPACE_FONT";

    private static bool InCi =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI"))
        || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));

    /// <summary>Skips the test when <paramref name="optOut" /> is 1 outside CI, and fails it otherwise.</summary>
    [DoesNotReturn]
    internal static void Missing(string optOut, string what, string fix)
    {
        Assert.SkipWhen(!InCi && Environment.GetEnvironmentVariable(optOut) == "1", $"{optOut}=1: {what}.");
        Assert.Fail($"{what}: {fix}, or set {optOut}=1 to skip this test outside CI.");
    }
}
