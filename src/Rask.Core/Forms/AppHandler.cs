using System.Reflection;

namespace Rask.Core.Forms;

/// <summary>The app's own method or lambda behind a handler, past what Rask put around it.</summary>
internal static class AppHandler
{
    internal static MethodInfo? MethodOf(Delegate? handler)
    {
        while (handler?.Target is IHandlerAdapter adapter)
        {
            handler = adapter.Inner;
        }

        return handler?.Method;
    }
}
