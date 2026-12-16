using System;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
/// Finds the application's user — the one aggregate that derives from Rask.Auth's <c>UserAggregate&lt;TKey&gt;</c>:
/// <c>public sealed class User : UserAggregate&lt;UserId&gt;</c> — and emits a <c>[ModuleInitializer]</c> naming it to
/// <c>Rask.Auth.AuthUser</c>, so <c>AddRaskAuth()</c> and <c>modelBuilder.AddRaskAuth()</c> need no type argument.
/// </summary>
/// <remarks>
/// <para>
/// The account itself — <c>Email</c>, <c>Password</c>, <c>EmailConfirmedAt</c>, <c>PasswordChangedAt</c>, <c>Roles</c>,
/// <c>TenantKey</c>, the stamps, the delete and the account calls — is the base class's, so nothing is generated into the
/// user and it need not be <c>partial</c>.
/// </para>
/// <para>
/// The binding closes over the type at compile time — generated, never reflected — which is what keeps the account tables
/// through a trimmed publish.
/// </para>
/// </remarks>
[Generator]
public sealed class AuthUserGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor Rask074 = new(
        "RASK074",
        "More than one user type",
        "'{0}' and '{1}' both derive from UserAggregate, so Rask cannot tell which one is this app's user; auth is left unwired. "
        + "Keep one user type — the other is an aggregate like any other, and derives from Aggregate to be mapped.",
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

        // Abstract or generic cannot be closed over.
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

        return new Candidate(
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            TypedValueOf(key),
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

    private readonly record struct Candidate(
        string FullyQualifiedName,
        string Key,
        TypedIdValue TypedValue,
        SymbolLocation? Location);
}
