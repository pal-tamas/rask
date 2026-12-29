using System.Runtime.CompilerServices;
using Rask.Core.Live;

namespace Rask.Server.Tests;

/// <summary>
///     In these tests a page's turn asked for while holding a lock that comes after it throws, whether or not anybody has the
///     turn: the order (<see cref="PageTurn" />) is checked at every take, not only where two threads happen to meet.
/// </summary>
internal static class TurnOrder
{
    [ModuleInitializer]
    internal static void Check() => PageTurn.OrderChecked = true;
}
