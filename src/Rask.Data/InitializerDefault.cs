namespace Rask.Data;

/// <summary>A property initializer's column default: a value made at model build, or the database's clock.</summary>
/// <param name="Value">Makes the value, or null for the clock.</param>
/// <param name="Utc">For the clock, whether it is a <see cref="DateTime" /> (<c>Clock.Now.UtcDateTime</c>).</param>
internal sealed record InitializerDefault(Func<object?>? Value, bool? Utc);
