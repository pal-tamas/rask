using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// The app's user — the aggregate that says IUser, whose credentials Rask.Auth generates into it — is written through
// entries of its own rather than the default Create, Update and Delete: an account is made, renamed, re-passworded and
// removed by Rask.Auth (Rask.Auth.AccountEntries), which hashes the password, checks the name, joins the tenant in flight
// and ends the sign-ins a new password ends. The app's own stored members ride along as further parameters —
// `User.Create(name, password, fullName)`, `User.Update(id, version, name, password, fullName)` (or without the
// version, and a blank password keeps it) and `User.Delete(id)`.
//
// The default writes cannot see the generated Password, so without this a user would get a Create that makes an account
// with no password around Rask.Auth.
public sealed partial class OperationGenerator
{
    private const string AccountEntriesFqn = "global::Rask.Auth.AccountEntries";

    // What the account entries take for themselves, which an own member's parameter may not shadow.
    private static readonly string[] AccountParameters = ["name", "password", "id", "version", "cancellationToken"];

    /// <summary>The entries an account gets, with the rule each asks and the app's own members it takes.</summary>
    /// <param name="Create">Whether <c>User.Create(name, password, …)</c> is generated.</param>
    /// <param name="CreateRule">What it asks: the rule of <c>Create</c>, or null for nothing.</param>
    /// <param name="Update">Whether <c>User.Update(id, [version,] name, password, …)</c> is generated.</param>
    /// <param name="UpdateRule">What it asks: the rule of <c>Update</c>, or null for nothing.</param>
    /// <param name="Delete">Whether <c>User.Delete(id)</c> is generated.</param>
    /// <param name="DeleteRule">What it asks: the rule of <c>Delete</c>, or null for nothing.</param>
    /// <param name="Own">The app's own stored members, a parameter each, in the default writes' order.</param>
    private sealed record AccountEntry(
        bool Create, WriteRule? CreateRule, bool Update, WriteRule? UpdateRule, bool Delete, WriteRule? DeleteRule,
        EquatableArray<AccountParameter> Own);

    /// <summary>One own member as the entries take it: <c>string? fullName = default</c>.</summary>
    private sealed record AccountParameter(string Type, string Name, string? Default);

    /// <summary>
    ///     The account's entries, what its operations class holds for them, the row types they take, and their Create and
    ///     Update as forms see them — what <c>Form.For(User.Create)</c> and <c>User.Editor(…)</c> are made from.
    /// </summary>
    private sealed record AccountWrites(AccountEntry Entry, string Members, EquatableArray<RowType> Rows, EquatableArray<Operation> Forms);

    /// <summary>
    ///     The entries of <paramref name="symbol" /> when it is the app's user (<see cref="AggregateShape.IsAccount" />),
    ///     or null: Create and Update when its own members can be written and it writes neither itself, Delete unless it
    ///     writes one.
    /// </summary>
    private static AccountWrites? AccountWritesOf(
        INamedTypeSymbol symbol, DeclaredRoles roles, List<Operation> operations, Compilation compilation, CancellationToken cancellationToken)
    {
        if (!AggregateShape.IsAccount(symbol))
        {
            return null;
        }

        var builder = CanDefault(symbol, compilation, cancellationToken);
        var own = builder?.Inputs.Where(static i => !IsSignInName(i.Value.Annotated)).ToList();
        var writable = own is not null && !Clashes(own, AccountParameters);

        var create = Asked(roles, CreateName, out var createRule) && writable && !WritesItself(symbol, operations, CreateName);
        var update = Asked(roles, UpdateName, out var updateRule) && writable && !WritesItself(symbol, operations, UpdateName);
        var delete = Asked(roles, DeleteName, out var deleteRule) && !WritesItself(symbol, operations, DeleteName);
        if (!create && !update && !delete)
        {
            return null;
        }

        var members = new StringBuilder();
        var parameters = new List<AccountParameter>();
        if ((create || update) && own is { Count: > 0 })
        {
            members.Append(builder!.Members.ToString());
            AppendDefaultUpdate(members, symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), own);
            parameters.AddRange(own.Select(static i => new AccountParameter(i.Value.Declared, Identifier(i.Value.Name), i.Value.EntryDefault)));
        }

        var entry = new AccountEntry(
            create, create ? createRule : null, update, update ? updateRule : null, delete, delete ? deleteRule : null,
            new EquatableArray<AccountParameter>(parameters));
        List<RowType> rows = (create || update) && builder is not null ? builder.Rows : [];
        var forms = AccountForms(symbol, entry, own ?? [], cancellationToken);
        return new AccountWrites(entry, members.ToString(), new EquatableArray<RowType>(rows), new EquatableArray<Operation>(forms));
    }

    // The account's Create and Update as a form takes them: the name, the password (blank on an update keeps it) and the
    // app's own members, a field each — what the editor (`User.Editor(…)`) and `Form.For(User.Create)` draw, the same
    // model for both. Their entries are AppendAccountEntries'; none when a member is no field a form holds.
    private static List<Operation> AccountForms(INamedTypeSymbol symbol, AccountEntry entry, List<DefaultInput> own, CancellationToken cancellationToken)
    {
        var location = SymbolLocation.From(symbol);
        var fqn = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var name = SignInNameField(symbol);
        var password = new FormField("Password", "string", null, Optional: true, Required: false, Text: true, Fill: null);
        var forms = new List<Operation>();
        if (entry.Create)
        {
            forms.Add(new Operation(
                CreateName, "", entry.CreateRule, AccountFormParameters(symbol, CreateName, name, password, "string", own), Factory: true,
                Location: location, ReturnType: fqn, Synthesized: true, Account: true));
        }

        if (entry.Update)
        {
            forms.Add(new Operation(
                UpdateName, "", entry.UpdateRule, AccountFormParameters(symbol, UpdateName, name, password, "string?", own), Factory: false,
                Location: location, Synthesized: true, ReturnsSelf: true, Account: true));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return forms.TrueForAll(static o => o.Parameters.All(static p => p.Field is not null)) ? forms : [];
    }

    private static EquatableArray<OperationParameter> AccountFormParameters(
        INamedTypeSymbol symbol, string operation, FormField name, FormField password, string passwordType, List<DefaultInput> own) =>
        new(
        [
            new OperationParameter("string", "name", null, name),
            new OperationParameter(passwordType, "password", null, password),
            .. own.Select(i => Parameter(
                string.Equals(operation, UpdateName, StringComparison.Ordinal) ? UpdateValue(i.Value) : i.Value with { Operation = operation }, symbol)),
        ]);

    // What the account signs in with, as text: its [SignInName] member — a string, or a value object of one text, whose
    // value an update's field starts from — or its address, the generated Email. Labelled as the member's [Display] names it.
    private static FormField SignInNameField(INamedTypeSymbol symbol)
    {
        var member = symbol.GetMembers().OfType<IPropertySymbol>().FirstOrDefault(static p => !p.IsStatic && IsSignInName(p));
        if (member is null)
        {
            return new FormField("Name", "string", null, Optional: false, Required: true, Text: true, Fill: "aggregate.Email");
        }

        var read = MemberField("Name", member.Type, optional: false, member, "aggregate", lift: false);
        var field = new FormField("Name", "string", null, Optional: false, Required: true, Text: true, Fill: read is { Text: true, Fill: { } fill } ? "(" + fill + ") ?? \"\"" : null)
        {
            Shape = read?.Shape,
        };
        return DisplaySource.DisplayOf(member) is { } display ? field with { Naming = DisplaySource.Written(display) } : field;
    }

    // `User.DryRunCreate(…)` / `User.DryRunUpdate(id, …)`: what the account's form asks as it is filled in. Its own fields'
    // value objects are checked as the form reads them; the name and the password Rask.Auth checks as it saves, and what it
    // refuses comes back under Name or Password.
    private static void AppendAccountDryRun(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        s.Append("    /// <summary>What <c>").Append(operation.Name)
            .AppendLine("(…)</c>'s form is refused for while it is filled in: nothing here — Rask.Auth checks the name and the password as it saves.</summary>");
        if (!operation.Factory)
        {
            s.AppendLine("    /// <param name=\"id\">The user's id.</param>");
            if (aggregate.Versioned)
            {
                s.AppendLine("    /// <param name=\"version\">The version the caller read, or null.</param>");
            }
        }

        AppendParameterDocs(s, operation);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the try.</param>");
        s.AppendLine("    /// <returns>No failure.</returns>");
        AppendHidden(s);
        s.Append("    public static ").Append(FailuresTask).Append(" DryRun").Append(operation.Name).Append('(');
        if (!operation.Factory)
        {
            s.Append(aggregate.IdType).Append(" id, ");
            if (aggregate.Versioned)
            {
                s.Append("global::Rask.Values.RowVersion? version, ");
            }
        }

        AppendParameters(s, operation);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.AppendLine("        global::System.Threading.Tasks.Task.FromResult<global::System.Collections.Generic.IReadOnlyList<global::Rask.Wire.FieldFailure>>([]);");
        s.AppendLine();
    }

    // A member marked [SignInName] is what the account signs in with: the entries' `name`, never a parameter of its own.
    private static bool IsSignInName(ISymbol member) =>
        member.GetAttributes().Any(static a =>
            a.AttributeClass is { Name: "SignInNameAttribute" } attribute &&
            string.Equals(attribute.ContainingNamespace?.ToDisplayString(), "Rask.Auth", StringComparison.Ordinal));

    // Whether the user writes `name` itself — a step, a factory or a method of that name — which its entry would hide.
    private static bool WritesItself(INamedTypeSymbol symbol, List<Operation> operations, string name) =>
        operations.Exists(o => string.Equals(o.Name, name, StringComparison.Ordinal)) ||
        symbol.GetMembers(name).OfType<IMethodSymbol>().Any(static m => m.MethodKind == MethodKind.Ordinary);

    // The rule the write asks, unless what it is given is no constant: then no entry rather than an open one (RASK172).
    private static bool Asked(DeclaredRoles roles, string write, out WriteRule? rule)
    {
        roles.TryGetValue(write, out var said);
        rule = said?.Rule;
        return said is not { Constant: false };
    }

    // `User.Create(…)`, `User.Update(…)` (with and without the version) and `User.Delete(id)`, in the extension block.
    private static void AppendAccountEntries(StringBuilder s, OperatedAggregate aggregate, AccountEntry account)
    {
        var generic = "<" + aggregate.FullyQualifiedName + ", " + aggregate.IdType + ">";
        var apply = account.Own.Count == 0
            ? "null"
            : Self + " => " + Self + "." + DefaultUpdateMethod + "(" + string.Join(", ", account.Own.Select(static p => p.Name)) + ")";

        if (account.Create)
        {
            s.Append("    /// <summary>Creates an account in the tenant in flight — its password hashed, its name checked, holding <c>Role.User</c> — and saves it with the app's own columns, its rules asked. Nobody is signed in to it.</summary>");
            s.AppendLine();
            s.AppendLine("    /// <param name=\"name\">What it signs in with: the address, or the <c>[SignInName]</c> name.</param>");
            s.AppendLine("    /// <param name=\"password\">Its password.</param>");
            AppendOwnDocs(s, account);
            s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the save.</param>");
            s.AppendLine("    /// <returns>The saved user.</returns>");
            s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
            s.Append("    public static ").Append(TaskFqn).Append('<').Append(aggregate.FullyQualifiedName).Append("> Create(string name, string password, ");
            AppendOwn(s, account);
            s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
            s.Append("        ").Append(AccountEntriesFqn).Append(".Create").Append(generic).Append('(').Append(RuleReference(aggregate, account.CreateRule))
                .Append(", name, password, ").Append(apply).AppendLine(", cancellationToken);");
            s.AppendLine();
        }

        if (account.Update)
        {
            if (aggregate.Versioned)
            {
                AppendAccountUpdate(s, aggregate, account, generic, apply, versioned: true);
            }

            AppendAccountUpdate(s, aggregate, account, generic, apply, versioned: false);
        }

        if (account.Delete)
        {
            AppendAccountDelete(s, aggregate, account, generic);
        }
    }

    private static void AppendAccountUpdate(
        StringBuilder s, OperatedAggregate aggregate, AccountEntry account, string generic, string apply, bool versioned)
    {
        s.Append("    /// <summary>Changes an account in one transaction: the app's own columns")
            .Append(versioned ? " at the version the caller read" : " on the user as it now stands")
            .AppendLine(", its rules asked; then what it signs in with, when that changed; then its password, unless it is blank — which ends that user's sign-ins.</summary>");
        s.AppendLine("    /// <param name=\"id\">The user's id.</param>");
        if (versioned)
        {
            s.AppendLine("    /// <param name=\"version\">The version the caller read: a save since is refused.</param>");
        }

        s.AppendLine("    /// <param name=\"name\">What it signs in with from now on.</param>");
        s.AppendLine("    /// <param name=\"password\">Its new password, or null or blank to keep the one it has.</param>");
        AppendOwnDocs(s, account);
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the transaction.</param>");
        s.AppendLine("    /// <returns>The user as saved.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append('<').Append(aggregate.FullyQualifiedName).Append("> Update(")
            .Append(aggregate.IdType).Append(" id, ").Append(versioned ? "global::Rask.Values.RowVersion version, " : "").Append("string name, string? password, ");
        AppendOwn(s, account);
        s.AppendLine("global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("        ").Append(AccountEntriesFqn).Append(".Update").Append(generic).Append('(').Append(RuleReference(aggregate, account.UpdateRule))
            .Append(", id, ").Append(versioned ? "version" : "null").Append(", name, password, ").Append(apply).AppendLine(", cancellationToken);");
        s.AppendLine();
    }

    // With no version the token takes no default, as the delete of an unversioned aggregate: the generated write's
    // Delete(id, db = null, token = default) is as near a call of the id alone, which the overload after it takes.
    private static void AppendAccountDelete(StringBuilder s, OperatedAggregate aggregate, AccountEntry account, string generic)
    {
        s.AppendLine("    /// <summary>Deletes an account with its sessions and passkeys, in one transaction, its rules asked.</summary>");
        s.AppendLine("    /// <param name=\"id\">The user's id.</param>");
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the delete.</param>");
        s.AppendLine("    /// <returns>A task that completes once the account is gone.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append(" Delete(").Append(aggregate.IdType)
            .AppendLine(" id, global::System.Threading.CancellationToken cancellationToken) =>");
        s.Append("        ").Append(AccountEntriesFqn).Append(".Delete").Append(generic).Append('(').Append(RuleReference(aggregate, account.DeleteRule))
            .AppendLine(", id, cancellationToken);");
        s.AppendLine();
        s.AppendLine("    /// <summary>Deletes an account with its sessions and passkeys, in one transaction, its rules asked.</summary>");
        s.AppendLine("    /// <param name=\"id\">The user's id.</param>");
        s.AppendLine("    /// <returns>A task that completes once the account is gone.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append(" Delete(").Append(aggregate.IdType).AppendLine(" id) =>");
        s.Append("        ").Append(aggregate.FullyQualifiedName).AppendLine(".Delete(id, global::System.Threading.CancellationToken.None);");
        s.AppendLine();
    }

    private static void AppendOwn(StringBuilder s, AccountEntry account)
    {
        foreach (var parameter in account.Own)
        {
            s.Append(parameter.Type).Append(' ').Append(parameter.Name);
            if (parameter.Default is { } value)
            {
                s.Append(" = ").Append(value);
            }

            s.Append(", ");
        }
    }

    private static void AppendOwnDocs(StringBuilder s, AccountEntry account)
    {
        foreach (var parameter in account.Own)
        {
            s.Append("    /// <param name=\"").Append(parameter.Name.TrimStart('@')).AppendLine("\">The app's own column of that name.</param>");
        }
    }
}
