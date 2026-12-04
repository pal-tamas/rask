#pragma warning disable
namespace Rask.Site.DataDemo;

internal static class QdbgProbe
{
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Ran() => System.Console.Out.WriteLine("[qdbg] datademo module initializer ran");
}
