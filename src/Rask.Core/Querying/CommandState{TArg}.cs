namespace Rask.Core;

#pragma warning disable RCS1263 // Roslynator reads no type parameters off a union's declaration
/// <summary>How the last run of a command with an argument stands (<see cref="CommandState" />); <see cref="Running{TArg}" /> says for what.</summary>
/// <remarks>Several may run at once, one for each argument: a row's own button asks <see cref="Command{TArg}.IsRunning" />.</remarks>
/// <typeparam name="TArg">What each run is about.</typeparam>
#pragma warning restore RCS1263
public union CommandState<TArg>(Idle, Running<TArg>, Done, Refused, Faulted)
    where TArg : notnull;
