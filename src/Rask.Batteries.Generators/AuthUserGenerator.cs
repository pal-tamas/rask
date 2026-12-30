using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
/// Finds the application's user — the one aggregate that says <c>Rask.Data.IUser</c> in a project referencing Rask.Auth:
/// <c>public sealed partial class User : Aggregate&lt;UserId&gt;, IUser</c> — and emits into it what signing in needs
/// (<c>Rask.Auth.IAccount</c>: the address, the password's hash, the confirmation, the roles), and a
/// <c>[ModuleInitializer]</c> naming it to <c>Rask.Auth.AuthUser</c>, so <c>AddRaskAuth()</c> and
/// <c>modelBuilder.AddRaskAuth()</c> need no type argument.
/// </summary>
/// <remarks>
/// <para>
/// The members keep the columns Rask.Auth's former base class had — <c>Email</c>, <c>PasswordHash</c>,
/// <c>EmailConfirmedAt</c>, <c>PasswordChangedAt</c>, <c>Roles</c>, <c>TenantKey</c> — and its traits (timestamps, a
/// version, a delete), so a users table made under it needs no migration. The credentials have private setters and change
/// only through <c>IAccount.Write</c>, which takes a change only Rask.Auth can make.
/// </para>
/// <para>
/// A user that is not <c>partial</c> gets nothing (RASK240 says so, with a fix). The binding closes over the type at
/// compile time — generated, never reflected — which is what keeps the account tables through a trimmed publish.
/// </para>
/// </remarks>
[Generator]
public sealed class AuthUserGenerator : IIncrementalGenerator
{
    /// <summary>RASK074: More than one user type.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class User : Aggregate<UserId>, IUser { }
    ///
    /// public sealed partial class Admin : Aggregate<AdminId>, IUser { }   // RASK074
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class User : Aggregate<UserId>, IUser { }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask074 = new(
        "RASK074",
        "More than one user type",
        "'{0}' and '{1}' both say IUser, so Rask cannot tell which one is this app's user; auth is left unwired. "
        + "Keep one user type — the other is an aggregate like any other, and does not need IUser to be mapped.",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "The user type is found rather than named, which needs there to be one. With two, "
                     + "picking either would map one users table and silently strand the other, "
                     + "and the app would look wired until the first sign-in.",
        helpLinkUri: DiagnosticHelp.Link("RASK074"));

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var candidates = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, _) => GetCandidate(ctx))
            .Where(static c => c is not null)
            .Select(static (c, _) => c!.Value);

        context.RegisterSourceOutput(candidates.Collect(), static (spc, all) => Emit(spc, all));
    }

    private static Candidate? GetCandidate(GeneratorSyntaxContext ctx)
    {
        if (ctx.Node is not ClassDeclarationSyntax declaration ||
            ctx.SemanticModel.GetDeclaredSymbol(declaration) is not INamedTypeSymbol symbol)
        {
            return null;
        }

        // One candidate per type: its first declaration speaks for every part.
        if (symbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() != declaration)
        {
            return null;
        }

        // Abstract or generic cannot be closed over, and a user that is not partial cannot be given its members (RASK240).
        if (symbol.IsAbstract || symbol.IsStatic || symbol.IsGenericType || !AggregateShape.IsAccount(symbol) ||
            KeyOf(symbol) is not { } key)
        {
            return null;
        }

        // A user type also needs the parameterless constructor registration builds a new user with.
        if (!symbol.InstanceConstructors.Any(static c =>
                c.Parameters.Length == 0 && c.DeclaredAccessibility == Accessibility.Public))
        {
            return null;
        }

        var keyName = key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        return new Candidate(
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            symbol.Name,
            symbol.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : string.Empty,
            new EquatableArray<string>(ContainersOf(symbol)),
            keyName,
            TypedValueOf(key),
            DeclaresOwnClaims(symbol),
            AggregateShape.DeclaresDelete(symbol),
            Declares(symbol, AggregateShape.CreatedAtName),
            Declares(symbol, AggregateShape.UpdatedAtName),
            SymbolLocation.From(symbol));
    }

    // The key the user's Aggregate<TKey> is closed with; null for a class that is no aggregate.
    private static ITypeSymbol? KeyOf(INamedTypeSymbol symbol)
    {
        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Aggregate", TypeArguments.Length: 1 } &&
                current.ContainingNamespace?.ToDisplayString() is "Rask.Data")
            {
                return current.TypeArguments[0];
            }
        }

        return null;
    }

    // The types the user is nested in, outermost first, as their partial declarations open: "partial class Outer".
    private static string[] ContainersOf(INamedTypeSymbol symbol)
    {
        var chain = new Stack<string>();
        for (var outer = symbol.ContainingType; outer is not null; outer = outer.ContainingType)
        {
            chain.Push(KeywordOf(outer) + " " + outer.Name);
        }

        return chain.ToArray();
    }

    private static string KeywordOf(INamedTypeSymbol type)
    {
        if (type.IsRecord)
        {
            return type.TypeKind == TypeKind.Struct ? "partial record struct" : "partial record";
        }

        return type.TypeKind == TypeKind.Struct ? "partial struct" : "partial class";
    }

    // A stamp the user declares itself, which the generated partial then leaves to it.
    private static bool Declares(INamedTypeSymbol symbol, string stamp) => !symbol.GetMembers(stamp).IsEmpty;

    // A Claims() of the app's own — `private IEnumerable<Claim> Claims() => [new("plan", Plan)];` — which the principal carries.
    private static bool DeclaresOwnClaims(INamedTypeSymbol symbol) =>
        symbol.GetMembers("Claims").OfType<IMethodSymbol>().Any(static m =>
            m is { IsStatic: false, Parameters.Length: 0, ExplicitInterfaceImplementations.Length: 0 } &&
            m.ReturnType is INamedTypeSymbol { Name: "IEnumerable", TypeArguments.Length: 1 } returned &&
            returned.TypeArguments[0] is { Name: "Claim" } claim &&
            string.Equals(claim.ContainingNamespace?.ToDisplayString(), "System.Security.Claims", StringComparison.Ordinal));

    // A typed id — `UserId(Guid Value)`, `UserId(int Value)`, `UserId(long Value)`, declared here or in a referenced
    // assembly — which the binding crosses with two lambdas, so Rask.Auth carries the value it holds without reflecting
    // over it.
    private static TypedIdValue TypedValueOf(ITypeSymbol key) =>
        TypedIdShape.Of(key) is var own and not TypedIdValue.None ? own : TypedIdShape.OfReferenced(key);

    private static void Emit(SourceProductionContext context, ImmutableArray<Candidate> candidates)
    {
        if (candidates.IsDefaultOrEmpty)
        {
            return;
        }

        var users = candidates
            .Distinct()
            .OrderBy(static c => c.FullyQualifiedName, StringComparer.Ordinal)
            .ToList();

        if (users.Count > 1)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask074,
                users[1].Location?.ToLocation(),
                users[0].FullyQualifiedName,
                users[1].FullyQualifiedName));
            return;
        }

        var user = users[0];
        context.AddSource("__RaskAuthUser.g.cs", SourceText.From(Binding(user), Encoding.UTF8));
        context.AddSource(user.Name + ".Account.g.cs", SourceText.From(Members(user), Encoding.UTF8));
    }

    private static string Binding(Candidate user)
    {
        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine();
        source.AppendLine("namespace Rask.Auth.Generated;");
        source.AppendLine();
        source.AppendLine("/// <summary>Names this assembly's user type to Rask.Auth.</summary>");
        source.AppendLine("internal static class __RaskAuthUser");
        source.AppendLine("{");
        source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        source.Append("    internal static void Initialize() => global::Rask.Auth.AuthUser.Use<")
            .Append(user.FullyQualifiedName).Append(", ").Append(user.Key);

        // A typed id's value is named in the first lambda when it is a number, so the call finds the int or long overload.
        source.AppendLine(user.TypedValue switch
        {
            TypedIdValue.Guid => ">(static value => new " + user.Key + "(value), static id => id.Value);",
            TypedIdValue.Int32 => ">(static (int value) => new " + user.Key + "(value), static id => id.Value);",
            TypedIdValue.Int64 => ">(static (long value) => new " + user.Key + "(value), static id => id.Value);",
            _ => ">();",
        });
        source.AppendLine("}");
        return source.ToString();
    }

    // An account can be deleted — its sessions and passkeys go with it — unless the user writes a Delete() of its own.
    private static void AppendDelete(StringBuilder source, Candidate user)
    {
        if (user.HasOwnDelete)
        {
            return;
        }

        source.AppendLine("    /// <summary>Marks the account deleted: its next <c>Save()</c> deletes it, its sessions and passkeys with it.</summary>");
        source.AppendLine("    public new void Delete() => base.Delete();");
        source.AppendLine();
    }

    // The stamps an account has, unless the user declares its own: Rask stamps them on save.
    private static string Stamps(Candidate user) =>
        (user.HasOwnCreatedAt ? "" : "    /// <summary>When the account was registered. Rask stamps it.</summary>\n    public global::Rask.Values.Moment CreatedAt { get; } = null!;\n\n") +
        (user.HasOwnUpdatedAt ? "" : "    /// <summary>When the account last changed. Rask stamps it.</summary>\n    public global::Rask.Values.Moment UpdatedAt { get; } = null!;\n");

    // The account's members, in the user's own partial. Public where the app reads them, private where only the mapping
    // does (TenantKey), and the credentials changed through IAccount.Write alone.
    private static string Members(Candidate user)
    {
        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine();
        if (user.Namespace.Length > 0)
        {
            source.Append("namespace ").Append(user.Namespace).AppendLine(";");
            source.AppendLine();
        }

        foreach (var container in user.Containers)
        {
            source.AppendLine(container);
            source.AppendLine("{");
        }

        source.Append(
            $$"""
            partial class {{user.Name}} : global::Rask.Auth.IAccount
            {
            {{Stamps(user)}}
                /// <summary>
                /// The address, trimmed and lower-cased. What the account signs in with, and unique — unless a property says
                /// [SignInName], when it is empty: such an account has no address.
                /// </summary>
                public string Email { get; private set; } = "";

                /// <summary>The password as it is stored: its hash, never shown. Only Rask.Auth sets or checks it.</summary>
                public global::Rask.Auth.PasswordHash Password { get; private set; } = global::Rask.Auth.PasswordHash.None;

                /// <summary>When the address was confirmed, or null while it has not been.</summary>
                public global::Rask.Values.Moment? EmailConfirmedAt { get; private set; }

                /// <summary>When the password last changed, or null when it never has since registering.</summary>
                public global::Rask.Values.Moment? PasswordChangedAt { get; private set; }

                /// <summary>The roles this user holds, such as <c>admin</c>. The principal carries each one.</summary>
                public global::System.Collections.Generic.IReadOnlyList<string> Roles { get; private set; } = [];

                /// <summary>Whether the address has been confirmed.</summary>
                public bool IsEmailConfirmed => EmailConfirmedAt is not null;

                // The tenant as the Guid Rask carries it, Guid.Empty for none: the indexed copy of TenantId, kept in step at
                // every save and read by Rask.Auth alone.
                private global::System.Guid TenantKey { get; set; }

            """);
        AppendDelete(source, user);
        AppendRoles(source);
        AppendAccountCalls(source, user);
        AppendAccess(source, user);

        foreach (var _ in user.Containers)
        {
            source.AppendLine("}");
        }

        return source.ToString();
    }

    // IsInRole, GrantRole, RevokeRole: the app's own to call.
    private static void AppendRoles(StringBuilder source) =>
        source.Append(
            """
                /// <summary>Whether this user holds <paramref name="role" />.</summary>
                /// <param name="role">The role.</param>
                /// <returns><see langword="true" /> when its name is among <see cref="Roles" />.</returns>
                public bool IsInRole(global::Rask.Role role) => global::System.Linq.Enumerable.Contains(Roles, role.Name, global::System.StringComparer.Ordinal);

                /// <summary>Gives this user <paramref name="role" />. Holding it already changes nothing.</summary>
                /// <param name="role">The role.</param>
                public void GrantRole(global::Rask.Role role)
                {
                    global::System.ArgumentException.ThrowIfNullOrWhiteSpace(role.Name, nameof(role));
                    if (!IsInRole(role))
                    {
                        Roles = [.. Roles, role.Name];
                    }
                }

                /// <summary>Takes <paramref name="role" /> away. Not holding it changes nothing.</summary>
                /// <param name="role">The role.</param>
                public void RevokeRole(global::Rask.Role role)
                {
                    global::System.ArgumentException.ThrowIfNullOrWhiteSpace(role.Name, nameof(role));
                    if (IsInRole(role))
                    {
                        Roles = [.. global::System.Linq.Enumerable.Where(Roles, r => !string.Equals(r, role.Name, global::System.StringComparison.Ordinal))];
                    }
                }

            """);

    // Register, sign in, sign out and the rest of an account's flows, on the user itself: each is IAuth's, on the host the
    // work is running on. The app's one way to them — Rask.Core's Auth keeps only what an app without accounts calls.
    private static void AppendAccountCalls(StringBuilder source, Candidate user)
    {
        AppendSignIns(source, user);
        AppendAccountUpkeep(source);
    }

    // Register, sign in and sign out.
    private static void AppendSignIns(StringBuilder source, Candidate user) =>
        source.Append(
            $$"""
                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.Register(string, string, string, string)" />
                public static global::System.Threading.Tasks.Task<global::Rask.Wire.AuthResult> Register(
                    string email, string password, string? returnUrl = null, string? firstRunToken = null) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.Register(email, password, returnUrl, firstRunToken);

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.Register{TUser}(string, string, global::System.Action{TUser}, string, string)" />
                public static global::System.Threading.Tasks.Task<global::Rask.Wire.AuthResult> Register(
                    string email, string password, global::System.Action<{{user.Name}}> apply, string? returnUrl = null, string? firstRunToken = null) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.Register(email, password, apply, returnUrl, firstRunToken);

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.SignIn(string, string, bool, string)" />
                public static global::System.Threading.Tasks.Task<global::Rask.Wire.AuthResult> SignIn(
                    string email, string password, bool remember = false, string? returnUrl = null) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.SignIn(email, password, remember, returnUrl);

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.SignInWithPasskey(bool, string)" />
                public static global::System.Threading.Tasks.Task<global::Rask.Wire.AuthResult> SignInWithPasskey(
                    bool remember = false, string? returnUrl = null) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.SignInWithPasskey(remember, returnUrl);

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.SignOut(string)" />
                public static global::System.Threading.Tasks.Task SignOut(string? returnUrl = null) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.SignOut(returnUrl);

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.SignOutOtherDevices" />
                public static global::System.Threading.Tasks.Task SignOutOtherDevices() =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.SignOutOtherDevices();

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.SignOutEverywhere(string)" />
                public static global::System.Threading.Tasks.Task SignOutEverywhere(string? returnUrl = null) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.SignOutEverywhere(returnUrl);

            """);

    // What a signed-in account, or one that forgot its password, does to itself; and the tenant it acts in.
    private static void AppendAccountUpkeep(StringBuilder source) =>
        source.Append(
            """
                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.SendPasswordReset(string)" />
                public static global::System.Threading.Tasks.Task<global::Rask.Wire.AuthResult> SendPasswordReset(string email) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.SendPasswordReset(email);

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.ResetPassword(string, string, string)" />
                public static global::System.Threading.Tasks.Task<global::Rask.Wire.AuthResult> ResetPassword(string userId, string token, string password) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.ResetPassword(userId, token, password);

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.ConfirmEmail(string, string)" />
                public static global::System.Threading.Tasks.Task<global::Rask.Wire.AuthResult> ConfirmEmail(string userId, string token) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.ConfirmEmail(userId, token);

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.AddPasskey(string)" />
                public static global::System.Threading.Tasks.Task<global::Rask.Wire.AuthResult> AddPasskey(string? name = null) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.AddPasskey(name);

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.RemovePasskey(global::System.Guid)" />
                public static global::System.Threading.Tasks.Task<global::Rask.Wire.AuthResult> RemovePasskey(global::System.Guid id) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.RemovePasskey(id);

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.ActInTenant(global::System.Guid, string)" />
                public static global::System.Threading.Tasks.Task<global::Rask.Wire.AuthResult> ActInTenant(global::System.Guid tenant, string? returnUrl = null) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.ActInTenant(tenant, returnUrl);

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.ActInTenant(long, string)" />
                public static global::System.Threading.Tasks.Task<global::Rask.Wire.AuthResult> ActInTenant(long tenant, string? returnUrl = null) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.ActInTenant(tenant, returnUrl);

                /// <inheritdoc cref="global::Rask.Core.Authentication.IAuth.LeaveTenant(string)" />
                public static global::System.Threading.Tasks.Task<global::Rask.Wire.AuthResult> LeaveTenant(string? returnUrl = null) =>
                    global::Rask.Core.Authentication.AccountsInFlight.Auth.LeaveTenant(returnUrl);

            """);

    // What Rask.Auth alone reaches: the tenant key, the carried Guid, the user's claims, and the one way its credentials change.
    private static void AppendAccess(StringBuilder source, Candidate user) =>
        source.Append(
            $$"""
                global::System.Guid global::Rask.Auth.IAccount.TenantKey => TenantKey;

                global::System.Guid global::Rask.Auth.IAccount.AccountId => global::Rask.Auth.AccountKeys.Of(Id);

                global::System.Collections.Generic.IEnumerable<global::System.Security.Claims.Claim> global::Rask.Auth.IAccount.Claims() => {{(user.HasOwnClaims ? "Claims()" : "[]")}};

                void global::Rask.Auth.IAccount.Write(global::Rask.Auth.AccountWrite write)
                {
                    global::System.ArgumentNullException.ThrowIfNull(write);
                    if (write.NewKey)
                    {
                        Id = global::Rask.Auth.AccountKeys.New<{{user.Key}}>();
                    }

                    if (write.Email is { } email)
                    {
                        Email = email;
                    }

                    if (write.Password is { } password)
                    {
                        Password = password;
                    }

                    if (write.Unconfirms)
                    {
                        EmailConfirmedAt = null;
                    }

                    if (write.EmailConfirmedAt is { } confirmed)
                    {
                        EmailConfirmedAt = confirmed;
                    }

                    if (write.PasswordChangedAt is { } changed)
                    {
                        PasswordChangedAt = changed;
                    }

                    if (write.Event is { } raised)
                    {
                        Raise(raised);
                    }
                }
            }

            """);

    private readonly record struct Candidate(
        string FullyQualifiedName,
        string Name,
        string Namespace,
        EquatableArray<string> Containers,
        string Key,
        TypedIdValue TypedValue,
        bool HasOwnClaims,
        bool HasOwnDelete,
        bool HasOwnCreatedAt,
        bool HasOwnUpdatedAt,
        SymbolLocation? Location);
}
