namespace Rask.Core;

/// <summary>The command is running for <paramref name="Argument" /> (<see cref="CommandState{TArg}" />).</summary>
/// <typeparam name="TArg">What each run is about.</typeparam>
/// <param name="Argument">What this run is about.</param>
public sealed record Running<TArg>(TArg Argument)
    where TArg : notnull;
