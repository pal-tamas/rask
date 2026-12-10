using Rask.Data;

namespace Rask.Auth.LongKey.Tests;

/// <summary>The account's id: a typed id over a <see cref="long" /> the store numbers.</summary>
/// <param name="Value">The number it holds.</param>
public readonly partial record struct UserId(long Value);

/// <summary>An account keyed by a typed id over a <see cref="long" />: <c>User : Aggregate&lt;UserId&gt;, IUser</c>.</summary>
public sealed partial class User : Aggregate<UserId>, IUser
{
}
