namespace Rask.Core;

/// <summary>The command's last run succeeded, with an answer (<see cref="CommandState{TArg, TResult}" />).</summary>
/// <typeparam name="TResult">What a run answers with.</typeparam>
/// <param name="Data">What it answered.</param>
public sealed record Done<TResult>(TResult Data);
