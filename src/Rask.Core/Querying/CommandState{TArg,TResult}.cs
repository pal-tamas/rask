namespace Rask.Core;

#pragma warning disable RCS1263 // Roslynator reads no type parameters off a union's declaration
/// <summary>How the last run of a command that answers stands (<see cref="CommandState" />); <see cref="Done{TResult}" /> holds the answer.</summary>
/// <typeparam name="TArg">What each run is about.</typeparam>
/// <typeparam name="TResult">What a run answers with.</typeparam>
#pragma warning restore RCS1263
public union CommandState<TArg, TResult>(Idle, Running<TArg>, Done<TResult>, Refused, Faulted)
    where TArg : notnull;
