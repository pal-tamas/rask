using Rask.Data;

namespace Rask.Auth.LongKey.Tests;

/// <summary>The account's id: a typed id over a <see cref="long" /> the store numbers.</summary>
/// <param name="Value">The number it holds.</param>
public readonly partial record struct UserId(long Value);

/// <summary>An account keyed by a typed id over a <see cref="long" />: <c>User : UserAggregate&lt;UserId&gt;</c>.</summary>
public sealed class User : UserAggregate<UserId>;
