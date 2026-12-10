using Microsoft.AspNetCore.Authorization;

namespace Rask.Data;

/// <summary>
///     Who may write what it sits on: <c>[Authorize(Roles = "Purser")]</c> on an aggregate, on one of its steps, or on a
///     member — ASP.NET's <see cref="Microsoft.AspNetCore.Authorization.AuthorizeAttribute" /> says the same on a class
///     or a method but cannot sit on a property, so this is the one an app writes, as it writes a page's or a handler's.
/// </summary>
/// <remarks>
///     <para>
///         On a member of an aggregate, the generated <c>Create</c> and <c>Update</c> write it only for a caller the rule
///         admits — for anyone else <c>Create</c> keeps the property's initializer and <c>Update</c> the stored value —
///         and the generated form and editor draw its field read-only. Work with no principal (a data step, a job, a
///         tenant <c>ForEach</c>) writes it freely.
///     </para>
///     <para>
///         An app that references <c>Rask.Data</c> is given a global using alias for the name <c>AuthorizeAttribute</c>, so
///         the app sees one <c>Authorize</c> even beside <c>using Microsoft.AspNetCore.Authorization;</c>; ASP.NET reads
///         it as it reads its own, through <see cref="IAuthorizeData" />.
///     </para>
/// </remarks>
// Open, as ASP.NET's is: an app's own `[PursersOnly] : AuthorizeAttribute` from before this one keeps compiling.
#pragma warning disable CA1813 // Avoid unsealed attributes
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Interface | AttributeTargets.Method | AttributeTargets.Property,
    AllowMultiple = true)]
public class AuthorizeAttribute : Attribute, IAuthorizeData
{
    /// <summary>Asks only that the caller is signed in.</summary>
    public AuthorizeAttribute()
    {
    }

    /// <summary>Asks the authorization policy named <paramref name="policy" />.</summary>
    /// <param name="policy">The policy's name.</param>
    public AuthorizeAttribute(string policy) => Policy = policy;

    /// <inheritdoc />
    public string? Policy { get; set; }

    /// <inheritdoc />
    public string? Roles { get; set; }

    /// <inheritdoc />
    public string? AuthenticationSchemes { get; set; }
}
#pragma warning restore CA1813
