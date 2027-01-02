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
// and ends the sign-ins a new password ends. What they take is a request, as every generated Create and Update does —
// `User.Create(new() { Name = …, Password = …, FullName = … })`, `User.Update(id, new() { FullName = … })` — with the app's
// own stored members beside the name and the password: what an update does not say stays, a blank password too, and a
// password is never read off the user nor written as JSON. The roles are no member of either: granting one is a step of
// its own (`user.GrantRole(Role.Admin)`).
//
// The default writes cannot see the generated Password, so without this a user would get a Create that makes an account
// with no password around Rask.Auth.
public sealed partial class OperationGenerator
{
    private const string AccountEntriesFqn = "global::Rask.Auth.AccountEntries";

    // What the account's requests and entries hold for themselves, which an own member may not take.
    private static readonly string[] AccountParameters = ["name", "password", "id", "version", "cancellationToken"];

    /// <summary>The entries an account gets, with the rule each asks.</summary>
    /// <param name="Create">Whether <c>User.Create(request)</c> is generated.</param>
    /// <param name="CreateRule">What it asks: the rule of <c>Create</c>, or null for nothing.</param>
    /// <param name="Update">Whether <c>User.Update(id, request)</c> is generated.</param>
    /// <param name="UpdateRule">What it asks: the rule of <c>Update</c>, or null for nothing.</param>
    /// <param name="Delete">Whether <c>User.Delete(id)</c> is generated.</param>
    /// <param name="DeleteRule">What it asks: the rule of <c>Delete</c>, or null for nothing.</param>
    private sealed record AccountEntry(
        bool Create, WriteRule? CreateRule, bool Update, WriteRule? UpdateRule, bool Delete, WriteRule? DeleteRule);

    /// <summary>
    ///     The account's entries, what its operations class holds for them, the row types they take, and their Create and
    ///     Update as the requests they take are made from.
    /// </summary>
    private sealed record AccountWrites(AccountEntry Entry, string Members, EquatableArray<RowType> Rows, EquatableArray<Operation> Writes);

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

        var entry = new AccountEntry(create, create ? createRule : null, update, update ? updateRule : null, delete, delete ? deleteRule : null);
        var writes = AccountOperations(symbol, entry, own ?? []);
        var members = new StringBuilder();
        if (writes.Count > 0 && own is { Count: > 0 })
        {
            // Told of each member the request cannot hold as it is stored, or start where the user does: left as it is.
            var untold = writes.SelectMany(static w => w.Parameters).Select(static p => HeldField(p)).OfType<FormField>()
                .Where(static f => Unfilled(f) || f.Unsaid).Select(static f => f.Property);
            members.Append(builder!.Members.ToString());
            AppendDefaultUpdate(members, symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), own, new HashSet<string>(untold, StringComparer.Ordinal));
        }

        cancellationToken.ThrowIfCancellationRequested();
        List<RowType> rows = writes.Count > 0 && builder is not null ? builder.Rows : [];
        return new AccountWrites(entry, members.ToString(), new EquatableArray<RowType>(rows), new EquatableArray<Operation>(writes));
    }

    // The account's Create and Update as their requests hold them: the name, the password (required of a new one, and blank on
    // an update keeps the one there is) and the app's own members.
    private static List<Operation> AccountOperations(INamedTypeSymbol symbol, AccountEntry entry, List<DefaultInput> own)
    {
        var location = SymbolLocation.From(symbol);
        var fqn = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var name = SignInNameField(symbol);
        var writes = new List<Operation>();
        if (entry.Create)
        {
            writes.Add(new Operation(
                CreateName, "", entry.CreateRule, AccountParametersOf(symbol, CreateName, name with { Fill = null, Needed = true }, "string", own), Factory: true,
                Location: location, ReturnType: fqn, Synthesized: true, Account: true));
        }

        if (entry.Update)
        {
            writes.Add(new Operation(
                UpdateName, "", entry.UpdateRule, AccountParametersOf(symbol, UpdateName, name, "string?", own), Factory: false,
                Location: location, Synthesized: true, ReturnsSelf: true, Account: true));
        }

        return writes;
    }

    // A password: typed into a password field that no password manager fills with the reader's own, never read back.
    private static FormField PasswordField(bool create) =>
        new("Password", "string?", null, Optional: false, Required: create, Text: true, Fill: null)
        {
            Filled = create,
            Needed = create,
            Secret = true,
            Shape = "new " + FieldShapeFqn + "(" + FieldKindFqn + ".Text) { Input = global::Rask.Core.InputType.Password, AutoComplete = \"new-password\" }",
        };

    private static EquatableArray<OperationParameter> AccountParametersOf(
        INamedTypeSymbol symbol, string operation, FormField name, string passwordType, List<DefaultInput> own) =>
        new(
        [
            new OperationParameter("string", "name", null, name),
            new OperationParameter(passwordType, "password", null, PasswordField(create: string.Equals(operation, CreateName, StringComparison.Ordinal))),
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
            return new FormField("Name", "string?", null, Optional: false, Required: true, Text: true, Fill: "aggregate.Email") { Filled = true };
        }

        var read = MemberField("Name", member.Type, optional: false, member, "aggregate", lift: false);
        var field = new FormField("Name", "string?", null, Optional: false, Required: true, Text: true, Fill: read is { Text: true, Fill: { } fill } ? fill : HeldText(member))
        {
            Filled = true,
            Shape = read?.Shape,
        };
        return DisplaySource.DisplayOf(member) is { } display ? field with { Naming = DisplaySource.Written(display) } : field;
    }

    // The text a value object written by hand holds, `readonly record struct Username(string Value)`: no rules of Rask's to
    // make a field by, but its column stores that text, so an update's name starts from it.
    private static string? HeldText(IPropertySymbol member) =>
        member.Type.GetMembers("Value").OfType<IPropertySymbol>().Any(static p =>
            p is { IsStatic: false, DeclaredAccessibility: Accessibility.Public, Type.SpecialType: SpecialType.System_String })
            ? "aggregate." + member.Name + ".Value"
            : null;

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

    // `User.Delete(id)`, in the extension block: the Create and Update take their requests, and are written beside them.
    private static void AppendAccountEntries(StringBuilder s, OperatedAggregate aggregate, AccountEntry account)
    {
        if (account.Delete)
        {
            AppendAccountDelete(s, aggregate, account, AccountGeneric(aggregate));
        }
    }

    // `User.Create(new() { … })`, a member of the user itself: beside `User.Create(user)`, which every aggregate has as an
    // extension, a target-typed `new() { … }` is as much a user as a request, and only a member comes before an extension.
    private static void AppendAccountCreate(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        s.AppendLine();
        s.AppendLine("    /// <summary>Runs <c>Create(…)</c> with what <paramref name=\"request\" /> holds: each member made into what the entry takes, every refusal under the member it names.</summary>");
        s.AppendLine("    /// <param name=\"request\">What the entry is given.</param>");
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the operation.</param>");
        s.AppendLine("    /// <returns>The saved aggregate, once committed.</returns>");
        s.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"").Append(Tool).AppendLine("\", \"1\")]");
        s.Append("    public static ").Append(TaskFqn).Append('<').Append(aggregate.FullyQualifiedName).Append("> ").Append(operation.Name).Append('(')
            .Append(RequestName(aggregate, operation)).Append(" request, ").Append(TokenFqn).AppendLine(" cancellationToken = default) =>");
        s.Append("        ").Append(aggregate.Name).Append("OperationForms.").Append(operation.Name).AppendLine("(request, cancellationToken);");
    }

    // `<global::Shop.User, global::Shop.UserId>`: the user and its key, as Rask.Auth's runs are closed over them.
    private static string AccountGeneric(OperatedAggregate aggregate) => "<" + aggregate.FullyQualifiedName + ", " + aggregate.IdType + ">";

    // The end of `User.Create(request)` and of what `User.Update(id, request)` runs: the request handed to Rask.Auth.
    private static void AppendAccountRun(StringBuilder s, OperatedAggregate aggregate, Operation operation, string request)
    {
        s.Append("            return await ").Append(AccountEntriesFqn).Append('.').Append(operation.Name).Append(AccountGeneric(aggregate)).Append('(')
            .Append(RuleReference(aggregate, operation.Rule)).Append(", ");
        if (operation.Factory)
        {
            s.Append("() => ").Append(AccountMade(operation)).Append('(').Append(request).AppendLine(", cancellationToken), cancellationToken).ConfigureAwait(false);");
        }
        else
        {
            s.Append("id, ").Append(aggregate.Versioned ? RequestVersion(aggregate, operation, request) : "null").Append(", ")
                .Append(Self).Append(" => ").Append(AccountMade(operation)).Append('(').Append(Self).Append(", ").Append(request)
                .AppendLine(", cancellationToken), cancellationToken).ConfigureAwait(false);");
        }

        s.AppendLine("        }");
        s.AppendLine();
    }

    // An account's request, as a field of its form is left: what its members are refused for, and what Rask.Auth would refuse of
    // the name, whatever else is still to be filled in.
    private static void AppendAccountCheck(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        s.Append("            _ = ").Append(operation.Name).Append("Read(input, failures").Append(Outs(operation)).AppendLine(");");
        s.Append("            return await ").Append(AccountEntriesFqn).Append(".Check").Append(AccountGeneric(aggregate)).Append("(failures, input.")
            .Append(HeldField(operation.Parameters[0])!.Property).Append(", ").Append(operation.Factory ? "default" : "input.__Id")
            .AppendLine(", cancellationToken).ConfigureAwait(false);");
        s.AppendLine("        }");
        s.AppendLine("    }");
    }

    private static string AccountMade(Operation operation) => "__Account" + operation.Name;

    // `__AccountCreate(request, token)` and `__AccountUpdate(aggregate, request, token)`, in the forms class: the request checked,
    // every refusal under its member at once, the app's own members written onto the user — a new one's by what is handed
    // back, as it is made after its name and password passed — and the name and password for Rask.Auth to take.
    private static void AppendAccountMade(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        if (!operation.Account)
        {
            return;
        }

        var user = aggregate.FullyQualifiedName;
        var request = RequestName(aggregate, operation);
        var own = operation.Parameters.Skip(2).ToList();
        var untold = own.Select(static p => HeldField(p)!).Where(f => operation.Factory ? f.Unsaid : Unfilled(f))
            .Select(f => ", " + UnsetName(f.Property) + ": " + (operation.Factory ? Unset(aggregate, "request", f) : "!request." + SetName(f.Property)));
        var written = own.Count == 0
            ? null
            : "." + DefaultUpdateMethod + "(" + string.Join(", ", own.Select(static p => Argument(p))) + string.Concat(untold) + ")";
        var returns = operation.Factory
            ? "(string Name, string Password, global::System.Action<" + user + ">? Apply)"
            : "(string? Name, string? Password)";
        s.AppendLine();
        s.Append("    private static async ").Append(TaskFqn).Append('<').Append(returns).Append("> ").Append(AccountMade(operation)).Append('(')
            .Append(operation.Factory ? "" : user + " aggregate, ").Append(request).Append(" request, ").Append(TokenFqn).AppendLine(" cancellationToken)");
        s.AppendLine("    {");
        if (!operation.Factory)
        {
            s.Append("        request = ").Append(operation.Name).AppendLine("Kept(aggregate, request);");
        }

        s.Append("        var __failures = new ").Append(FailureListFqn).AppendLine("(await global::Rask.Core.Forms.RequestRules.Check(request, cancellationToken).ConfigureAwait(false));");
        s.Append("        if (!").Append(operation.Name).Append("Read(request, __failures").Append(Outs(operation)).AppendLine(") || __failures.Count > 0)");
        s.AppendLine("        {");
        s.AppendLine("            throw global::Rask.Data.GeneratedOperations.Refused(__failures);");
        s.AppendLine("        }");
        s.AppendLine();
        var (name, password) = (Argument(operation.Parameters[0]), Argument(operation.Parameters[1]));
        if (operation.Factory)
        {
            s.Append("        return (").Append(name).Append(", ").Append(password).Append(", ")
                .Append(written is null ? "null" : Self + " => " + Self + written).AppendLine(");");
        }
        else
        {
            if (written is not null)
            {
                s.Append("        aggregate").Append(written).AppendLine(";");
            }

            s.Append("        return (").Append(name).Append(", ").Append(password).AppendLine(");");
        }

        s.AppendLine("    }");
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
        AppendDeleteTries(s, aggregate, AccountEntriesFqn + ".TryDelete" + generic + "(" + RuleReference(aggregate, account.DeleteRule), ownDelete: "");
    }
}
