using System.ComponentModel;

namespace Rask.Data;

/// <summary>
///     Framework plumbing: what Rask.Auth's <c>UserAggregate&lt;TKey&gt;</c> implements, so the build and the runtime find
///     the app's user — the row <c>User.Current</c> returns. An app derives from <c>UserAggregate&lt;TKey&gt;</c> and never
///     names this (RASK351 says so).
/// </summary>
/// <remarks>Public only because Rask.Auth and the code generated into an app's assembly name it.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IUser;
