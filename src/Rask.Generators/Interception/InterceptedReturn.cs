namespace Rask.Generators.Interception;

/// <summary>What an intercepted method hands back, which decides whether its interceptor waits for it.</summary>
internal enum InterceptedReturn
{
    Void,
    Value,
    Task,
    ValueTask,
}
