using System.Reflection;
using System.Runtime.CompilerServices;
using Rask.Core;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     In these journeys a page's turn asked for while holding a lock that comes after it throws, whether or not anybody has
///     the turn (<c>PageTurn.OrderChecked</c>, as in Rask.Server.Tests): real pages, real presses, every take checked.
/// </summary>
internal static class TurnOrder
{
#pragma warning disable S3011 // Rask.Core shows this suite no internals; a switch that is gone fails every test here
    [ModuleInitializer]
    internal static void Check()
    {
        var turn = typeof(Component).Assembly.GetType("Rask.Core.Live.PageTurn", throwOnError: true)!;
        var check = turn.GetProperty("OrderChecked", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("PageTurn.OrderChecked is gone: this suite no longer checks the order of the page's locks.");
        check.SetValue(null, true);
    }
#pragma warning restore S3011
}
