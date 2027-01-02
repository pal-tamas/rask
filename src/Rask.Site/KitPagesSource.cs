using System.Runtime.CompilerServices;

namespace Rask.Site;

/// <summary>Tells the kit where its pages' Markdown is: among the texts this app carries where it draws the pages, and nowhere in the published app, which fetches them.</summary>
internal static class KitPagesSource
{
    [ModuleInitializer]
    internal static void Say() => Kit.KitPages.Source = static name => typeof(KitPagesSource).Assembly.GetManifestResourceStream(name);
}
