using System.Runtime.CompilerServices;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests;

/// <summary>This suite tests the markup itself, closed and hidden parts included: the kit's own lists and windows.</summary>
internal static class ReadsMarkup
{
    [ModuleInitializer]
    internal static void Say() => Rendered.ReadsMarkup = true;
}
