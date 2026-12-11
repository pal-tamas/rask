namespace Rask;

/// <summary>
///     A role a signed-in user holds: <see cref="Admin" />, <see cref="User" />, or one of the app's own —
///     <c>new Role("billing")</c>, kept beside the code that asks for it.
/// </summary>
/// <remarks>
///     <code>
///     user.GrantRole(Role.Admin);
///     if (Current.IsInRole(Role.Admin)) { … }
///     Authorize(Role.Admin)[Ui.Button["Delete"]]
///     </code>
///     <para>
///         The principal carries it as its <see cref="Name" /> — one <c>ClaimTypes.Role</c> claim each — so
///         <c>[Authorize(Roles = "admin")]</c>, a policy's <c>RequireRole("admin")</c> and every role stored before keep
///         reading the same text.
///     </para>
/// </remarks>
/// <param name="Name">The role's name, as the principal carries it and the user's row keeps it.</param>
public readonly record struct Role(string Name)
{
    /// <summary>The administrator: the first account to register holds it, and it opens <c>/_rask</c>.</summary>
    public static Role Admin { get; } = new("admin");

    /// <summary>The ordinary signed-in user: every account after the first holds it.</summary>
    public static Role User { get; } = new("user");

    /// <summary>The role's name.</summary>
    /// <returns><see cref="Name" />.</returns>
    public override string ToString() => Name;
}
