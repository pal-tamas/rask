using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Shared;

/// <summary>
///     A call of an entry that lists the members of its generated request as parameters — <c>Product.Create(name, price)</c>,
///     <c>Product.Update(id, version, name, price)</c> — which no entry takes any more: what each argument is for.
/// </summary>
/// <remarks>
///     The parameters were the request's members in their order, so a positional argument is told by its place and a named
///     one by its name. Shared by the analyzer that reports the call and the quick-fix that rewrites it.
/// </remarks>
internal sealed class RequestCall
{
    private const string CreateName = "Create";
    private const string UpdateName = "Update";
    private const string CreateRequest = "CreateRequest";
    private const string UpdateRequest = "UpdateRequest";
    private const string TokenName = "cancellationToken";

    private RequestCall(
        INamedTypeSymbol aggregate, INamedTypeSymbol request, string entry, IReadOnlyList<ArgumentSyntax> lead,
        IReadOnlyList<(IPropertySymbol Member, ArgumentSyntax Argument)> given, ArgumentSyntax? token)
    {
        Aggregate = aggregate;
        Request = request;
        Entry = entry;
        Lead = lead;
        Given = given;
        Token = token;
    }

    /// <summary>The aggregate the entry is called on.</summary>
    public INamedTypeSymbol Aggregate { get; }

    /// <summary>The request the entry takes: <c>Product.CreateRequest</c>.</summary>
    public INamedTypeSymbol Request { get; }

    /// <summary>The entry to call: the opener's name.</summary>
    public string Entry { get; }

    /// <summary>What stays before the request: an update's id and version, or the aggregate in hand.</summary>
    public IReadOnlyList<ArgumentSyntax> Lead { get; }

    /// <summary>The member of the request each argument is for, as they are written.</summary>
    public IReadOnlyList<(IPropertySymbol Member, ArgumentSyntax Argument)> Given { get; }

    /// <summary>The cancellation token given, or null.</summary>
    public ArgumentSyntax? Token { get; }

    /// <summary>The call as one that lists the request's members, or null for any other call — one that binds among them.</summary>
    /// <param name="call">The call.</param>
    /// <param name="model">The semantic model of its tree.</param>
    /// <param name="cancellationToken">Cancels the look-up.</param>
    /// <returns>What each argument is for, or null.</returns>
    public static RequestCall? Of(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken)
    {
        if (call.Expression is not MemberAccessExpressionSyntax { Name: IdentifierNameSyntax { Identifier.ValueText: var name } } access ||
            model.GetSymbolInfo(access.Expression, cancellationToken).Symbol is not INamedTypeSymbol aggregate ||
            RequestOf(aggregate, name) is not var (request, entry) ||
            model.GetSymbolInfo(call, cancellationToken).Symbol is not null)
        {
            return null;
        }

        var arguments = call.ArgumentList.Arguments.ToList();
        var token = arguments.Find(static a => Named(a, TokenName)) ?? arguments.FindLast(a => a.NameColon is null && IsToken(a, model, cancellationToken));
        if (token is not null)
        {
            arguments.Remove(token);
        }

        var lead = new List<ArgumentSyntax>();
        if (string.Equals(request.Name, UpdateRequest, StringComparison.Ordinal) && !TakeLead(arguments, lead, aggregate, model, cancellationToken))
        {
            return null;
        }

        // One argument of no known type may well be the request, read from something that does not bind itself.
        return arguments.Exists(a => IsRequest(a, request, model, cancellationToken)) ||
               (arguments.Count == 1 && TypeOf(arguments[0], model, cancellationToken) is IErrorTypeSymbol) ||
               MembersFor(arguments, request) is not { } given
            ? null
            : new RequestCall(aggregate, request, entry, lead, given, token);
    }

    /// <summary>
    ///     The members a row generated for the app's drafts is made of where it is made by parameters —
    ///     <c>new StampRow("paid")</c>, or <c>new("paid")</c> where one is asked for — which it has none of any more; null for any
    ///     other creation.
    /// </summary>
    /// <param name="made">The creation.</param>
    /// <param name="model">The semantic model of its tree.</param>
    /// <param name="cancellationToken">Cancels the look-up.</param>
    /// <returns>The row type, and each member and its argument.</returns>
    public static (INamedTypeSymbol Row, List<(IPropertySymbol Member, ArgumentSyntax Argument)> Given)? RowOf(
        BaseObjectCreationExpressionSyntax made, SemanticModel model, CancellationToken cancellationToken)
    {
        if (made is not { Initializer: null, ArgumentList.Arguments: { Count: > 0 } arguments } || model.GetSymbolInfo(made, cancellationToken).Symbol is not null)
        {
            return null;
        }

        var type = model.GetTypeInfo(made, cancellationToken);
        return (type.Type ?? type.ConvertedType) is INamedTypeSymbol { IsRecord: true } row && IsGeneratedRow(row) && MembersFor(arguments, row) is { } given
            ? (row, given)
            : null;
    }

    // `public sealed record StampRow`, written by the operation generator beside the child.
    private static bool IsGeneratedRow(INamedTypeSymbol type) =>
        type.Name.EndsWith("Row", StringComparison.Ordinal) &&
        type.GetAttributes().Any(static a => a.AttributeClass is { Name: "GeneratedCodeAttribute" } && a.ConstructorArguments.Length > 0 &&
                                             string.Equals(a.ConstructorArguments[0].Value as string, "Rask.Operations", StringComparison.Ordinal));

    /// <summary>The members of a request or of a row of one that a call gave as parameters, in the parameters' order.</summary>
    /// <param name="type">The request, or its row.</param>
    /// <returns>Its generated members, without what is no value of its own (<c>Version</c>).</returns>
    public static List<IPropertySymbol> MembersOf(INamedTypeSymbol type)
    {
        var members = type.GetMembers().OfType<IPropertySymbol>()
            .Where(static p => p is { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public, SetMethod: not null, GetMethod: not null } &&
                               !(string.Equals(p.Name, "Version", StringComparison.Ordinal) && IsRowVersion(p.Type)))
            .ToList();

        // The app's own half of a partial request may declare members too; what was a parameter is in the generated one.
        var generated = members.Where(static p => p.DeclaringSyntaxReferences.Any(static r => r.SyntaxTree.FilePath.EndsWith(".g.cs", StringComparison.Ordinal))).ToList();
        return generated.Count > 0 ? generated : members;
    }

    /// <summary>The member each argument is for — by its name, else by its place — or null when one is for none.</summary>
    /// <param name="arguments">The arguments, as they are written.</param>
    /// <param name="type">The request, or its row.</param>
    /// <returns>Each member and its argument, or null.</returns>
    public static List<(IPropertySymbol Member, ArgumentSyntax Argument)>? MembersFor(IReadOnlyList<ArgumentSyntax> arguments, INamedTypeSymbol type)
    {
        var members = MembersOf(type);
        var given = new List<(IPropertySymbol Member, ArgumentSyntax Argument)>();
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            var member = argument.NameColon is { Name.Identifier.ValueText: var name }
                ? members.Find(m => string.Equals(m.Name, Capitalised(name), StringComparison.Ordinal))
                : members.ElementAtOrDefault(i);
            if (member is null || given.Exists(g => SymbolEqualityComparer.Default.Equals(g.Member, member)) || argument.RefKindKeyword.RawKind != 0 ||
                (argument.Expression is CollectionExpressionSyntax && member.Type.SpecialType != SpecialType.None))
            {
                return null;
            }

            given.Add((member, argument));
        }

        return given;
    }

    // The request the entry `name` takes and the entry to call: a create's opener — the one named so, or the only one there is,
    // as the parameters were always listed by a Create — or the Update of an aggregate that opens it with the request.
    private static (INamedTypeSymbol Request, string Entry)? RequestOf(INamedTypeSymbol aggregate, string name)
    {
        // The app's user opens neither: Rask.Auth runs both, unless the user writes one of its own.
        if (IsAccount(aggregate) && name is (CreateName or UpdateName) && !aggregate.GetMembers(name).OfType<IMethodSymbol>().Any())
        {
            return Nested(aggregate, name + "Request") is { } accounts ? (accounts, name) : null;
        }

        if (string.Equals(name, UpdateName, StringComparison.Ordinal))
        {
            return Nested(aggregate, UpdateRequest) is { } update && Takers(aggregate, update, isStatic: false).Any() ? (update, UpdateName) : null;
        }

        if (Nested(aggregate, CreateRequest) is not { } create)
        {
            return null;
        }

        var openers = Takers(aggregate, create, isStatic: true).Select(static m => m.Name).Distinct(StringComparer.Ordinal).ToList();
        if (openers.Contains(name, StringComparer.Ordinal))
        {
            return (create, name);
        }

        return string.Equals(name, CreateName, StringComparison.Ordinal) && openers.Count == 1 ? (create, openers[0]) : null;
    }

    // The app's user says Rask.Data's IUser.
    private static bool IsAccount(INamedTypeSymbol aggregate) =>
        aggregate.AllInterfaces.Any(static i => i is { Name: "IUser", ContainingNamespace: { Name: "Data", ContainingNamespace.Name: "Rask" } });

    private static INamedTypeSymbol? Nested(INamedTypeSymbol aggregate, string request) => aggregate.GetTypeMembers(request).FirstOrDefault();

    private static IEnumerable<IMethodSymbol> Takers(INamedTypeSymbol aggregate, INamedTypeSymbol request, bool isStatic) =>
        aggregate.GetMembers().OfType<IMethodSymbol>().Where(m =>
            m is { MethodKind: MethodKind.Ordinary, DeclaredAccessibility: Accessibility.Public, Parameters.Length: > 0 } && m.IsStatic == isStatic &&
            SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, request));

    // Takes off the arguments what an update is called on: the aggregate in hand, or its id and the version read.
    private static bool TakeLead(
        List<ArgumentSyntax> arguments, List<ArgumentSyntax> lead, INamedTypeSymbol aggregate, SemanticModel model, CancellationToken cancellationToken)
    {
        var self = char.ToLowerInvariant(aggregate.Name[0]) + aggregate.Name.Substring(1);
        var id = arguments.Find(static a => Named(a, "id")) ?? arguments.Find(a => Named(a, self) && IsA(a, aggregate, model, cancellationToken)) ??
                 arguments.FirstOrDefault(static a => a.NameColon is null);
        if (id is null)
        {
            return false;
        }

        arguments.Remove(id);
        lead.Add(id);
        if (IsA(id, aggregate, model, cancellationToken))
        {
            return true;
        }

        var version = arguments.Find(static a => Named(a, "version")) ??
                      (arguments.FirstOrDefault() is { NameColon: null } next && IsVersion(next, model, cancellationToken) ? next : null);
        if (version is not null)
        {
            arguments.Remove(version);
            lead.Add(version);
        }

        return true;
    }

    // `X.Create(new() { … })` with a mistake inside it is a call of the new kind: the compiler says what is wrong with it.
    private static bool IsRequest(ArgumentSyntax argument, INamedTypeSymbol request, SemanticModel model, CancellationToken cancellationToken) =>
        argument.Expression is ImplicitObjectCreationExpressionSyntax { ArgumentList.Arguments: var given }
            // `new("ABC")` was a parameter's value object, though the compiler, finding no such overload, takes it for the request.
            ? given.Count == 0
            : SymbolEqualityComparer.Default.Equals(TypeOf(argument, model, cancellationToken), request);

    private static bool IsToken(ArgumentSyntax argument, SemanticModel model, CancellationToken cancellationToken) =>
        TypeOf(argument, model, cancellationToken) is { Name: "CancellationToken", ContainingNamespace.Name: "Threading" };

    private static bool IsVersion(ArgumentSyntax argument, SemanticModel model, CancellationToken cancellationToken) =>
        TypeOf(argument, model, cancellationToken) is { } type && IsRowVersion(type);

    // Rask.Values.RowVersion, nullable or not.
    private static bool IsRowVersion(ITypeSymbol type) =>
        (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type)
        is { Name: "RowVersion", ContainingNamespace.Name: "Values" };

    private static bool IsA(ArgumentSyntax argument, INamedTypeSymbol aggregate, SemanticModel model, CancellationToken cancellationToken) =>
        SymbolEqualityComparer.Default.Equals(TypeOf(argument, model, cancellationToken), aggregate);

    private static ITypeSymbol? TypeOf(ArgumentSyntax argument, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetTypeInfo(argument.Expression, cancellationToken).Type;

    private static bool Named(ArgumentSyntax argument, string name) =>
        string.Equals(argument.NameColon?.Name.Identifier.ValueText, name, StringComparison.Ordinal);

    private static string Capitalised(string name) => char.ToUpperInvariant(name[0]) + name.Substring(1);
}
