using System.Runtime.CompilerServices;
using Rendered = Rask.Testing.Rendered;

namespace Rask.DevTools.Tests;

/// <summary>This suite tests the markup itself, closed and hidden parts included: the panel's hidden fields, which the runtime writes its reports into.</summary>
internal static class ReadsMarkup
{
    [ModuleInitializer]
    internal static void Say() => Rendered.ReadsMarkup = true;
}
