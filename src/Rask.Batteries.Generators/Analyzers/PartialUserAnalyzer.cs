using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK240 — the app's user (<c>class User : Aggregate&lt;UserId&gt;, IUser</c>, in a project referencing Rask.Auth) is
///     not <c>partial</c>, so the build cannot generate into it what signing in needs.
/// </summary>
/// <remarks>
///     The address, the password's hash, the confirmation and the roles are generated into the user's own class (see
///     <see cref="AuthUserGenerator" />), which takes a <c>partial</c> declaration. An error; the quick-fix adds the keyword.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PartialUserAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK240: The user is not partial.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class User : Aggregate<UserId>, IUser { }   // RASK240
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class User : Aggregate<UserId>, IUser { }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask240 = new(
        "RASK240",
        "The user is not partial",
        "'{0}' says IUser, so Rask generates its sign-in members into it — declare it partial: 'public sealed partial class {0}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The app's user says IUser and the project references Rask.Auth, so the build generates the account into "
                     + "it — Email, Password (its hash), EmailConfirmedAt, PasswordChangedAt, Roles, GrantRole — in a partial "
                     + "declaration of its own. A class that is not partial cannot take them, and the app would not sign anyone "
                     + "in. The quick-fix adds 'partial'.",
        helpLinkUri: DiagnosticHelp.Link("RASK240"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask240);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(Analyze, SymbolKind.NamedType);
    }

    private static void Analyze(SymbolAnalysisContext context)
    {
        if (context.Symbol is not INamedTypeSymbol { TypeKind: TypeKind.Class, IsAbstract: false, IsStatic: false } type ||
            type.IsGenericType || AggregateShape.IsPartialClass(type) || AggregateShape.WantedAccountOf(type) is null)
        {
            return;
        }

        foreach (var reference in type.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax(context.CancellationToken) is ClassDeclarationSyntax declaration &&
                !declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rask240, declaration.Identifier.GetLocation(), type.Name));
            }
        }
    }
}
