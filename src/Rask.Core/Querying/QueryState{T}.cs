namespace Rask.Core;

#pragma warning disable RCS1263 // Roslynator reads no type parameters off a union's declaration
/// <summary>
///     What a query holds, one case at a time: nothing yet, rows, or a failure with no rows at all.
/// </summary>
/// <remarks>
///     <code>
///     Drivers.State switch
///     {
///         Pending => Ui.Skeleton,
///         Failed => P["The drivers could not be read."],
///         Loaded&lt;List&lt;DriverRead&gt;&gt; drivers => Ul[drivers.Data.Select(d => Li[d.Name])],
///     }
///     </code>
///     A read that refreshes rows already on screen is not <see cref="Pending" />: the rows stay
///     (<see cref="Query{T}.IsFetching" /> says a read is on its way). One that fails leaves them too, with
///     <see cref="Loaded{T}.Error" /> beside them.
/// </remarks>
/// <typeparam name="T">What the query reads.</typeparam>
#pragma warning restore RCS1263
public union QueryState<T>(Pending, Loaded<T>, Failed);
