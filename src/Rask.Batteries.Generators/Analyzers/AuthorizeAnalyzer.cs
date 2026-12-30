using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK228 — an aggregate's <c>[Authorize(Policy = "…")]</c> names a policy nothing registers: no requirement of that
///     name with a handler in the app (which Rask registers by itself), and no <c>AddPolicy("…")</c>. RASK229 —
///     <c>Authorize(product, nameof(Product.Mark))</c> or <c>IsAuthorized</c> names no write of the aggregate.
/// </summary>
/// <remarks>
///     A policy nobody registers refuses every write it guards, at run time and for everyone; a name that is no write
///     throws where the page asks it. Both are caught here instead, as the build reads them.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AuthorizeAnalyzer : DiagnosticAnalyzer
{
    private const string AuthorizeData = "Microsoft.AspNetCore.Authorization.IAuthorizeData";
    private const string OperationParameter = "operation";

    /// <summary>RASK228: An aggregate's [Authorize] names a policy nothing registers.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.AspNetCore.Authorization;
    ///
    /// [Authorize(Policy = "Curators")]   // RASK228
    /// public sealed partial class Product : Aggregate<ProductId> { }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.AspNetCore.Authorization;
    ///
    /// public sealed record OwnsProduct : IAuthorizationRequirement;
    ///
    /// public sealed class OwnsProductHandler : AuthorizationHandler<OwnsProduct, Product>
    /// {
    ///     protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, OwnsProduct requirement, Product resource) =>
    ///         Task.CompletedTask;
    /// }
    ///
    /// [Authorize(Policy = nameof(OwnsProduct))]
    /// public sealed partial class Product : Aggregate<ProductId> { }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask216 = new(
        "RASK228",
        "An aggregate's [Authorize] names a policy nothing registers",
        "'{0}' asks the policy '{1}', which nothing registers, so it would refuse everyone: declare a requirement '{1}' "
        + "with a parameterless constructor and an AuthorizationHandler<{1}> or AuthorizationHandler<{1}, {2}> (Rask "
        + "registers both), or AddPolicy(\"{1}\", …) by hand",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Rask registers every AuthorizationHandler<TRequirement> and AuthorizationHandler<TRequirement, TResource> "
                     + "of the app and a policy named after the requirement, so [Authorize(Policy = nameof(OwnsShelf))] on an "
                     + "aggregate is met by its handler with the aggregate as the resource. A policy named otherwise has to be "
                     + "added by hand with AddPolicy; one neither way is asked of an empty policy provider and refuses every "
                     + "write it guards.",
        helpLinkUri: DiagnosticHelp.Link("RASK228"),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <summary>RASK229: An authorization check names no write of the aggregate.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public decimal Price { get; private set; }
    ///
    ///     public bool IsFree() => Price == 0;
    ///
    ///     public void Reprice(decimal price) => Price = price;
    /// }
    ///
    /// public static class Gate
    /// {
    ///     public static Task<bool> CanReprice(Product product) =>
    ///         Current.IsAuthorized(product, nameof(Product.IsFree));   // RASK229
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public decimal Price { get; private set; }
    ///
    ///     public bool IsFree() => Price == 0;
    ///
    ///     public void Reprice(decimal price) => Price = price;
    /// }
    ///
    /// public static class Gate
    /// {
    ///     public static Task<bool> CanReprice(Product product) =>
    ///         Current.IsAuthorized(product, nameof(Product.Reprice));
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask217 = new(
        "RASK229",
        "An authorization check names no write of the aggregate",
        "'{0}' has no write named '{1}', so asking whether it may be run throws: name one of {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Authorize(x, nameof(X.M)), Authorize<X>(…), Current.IsAuthorized and principal.IsAuthorized ask the rule "
                     + "of one write of the aggregate by its name: a step, a factory, Create, Update, Save, or Delete for one "
                     + "that can be deleted. Any other name has no rule to ask.",
        helpLinkUri: DiagnosticHelp.Link("RASK229"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rask216, Rask217];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterOperationAction(AnalyzeCheck, OperationKind.Invocation);
        context.RegisterCompilationStartAction(static start =>
        {
            var registered = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
            var asked = new ConcurrentBag<(string Policy, string Owner, string Resource, Location Location)>();

            start.RegisterSymbolAction(symbol => Collect((INamedTypeSymbol)symbol.Symbol, registered, asked), SymbolKind.NamedType);
            start.RegisterOperationAction(call => CollectAddPolicy((IInvocationOperation)call.Operation, registered), OperationKind.Invocation);
            start.RegisterCompilationEndAction(end =>
            {
                foreach (var (policy, owner, resource, location) in asked.Where(a => !registered.ContainsKey(a.Policy)))
                {
                    end.ReportDiagnostic(Diagnostic.Create(Rask216, location, owner, policy, resource));
                }
            });
        });
    }

    // A handler's requirement Rask registers a policy for, and the policies an aggregate and its methods ask.
    private static void Collect(
        INamedTypeSymbol type,
        ConcurrentDictionary<string, bool> registered,
        ConcurrentBag<(string Policy, string Owner, string Resource, Location Location)> asked)
    {
        if (AuthorizationHandlers.RequirementOf(type) is { } requirement && AuthorizationHandlers.IsMadeBare(requirement))
        {
            registered[requirement.Name] = true;
        }

        if (!AggregateShape.IsAggregate(type))
        {
            return;
        }

        foreach (var symbol in new ISymbol[] { type }.Concat(type.GetMembers().OfType<IMethodSymbol>()))
        {
            foreach (var attribute in symbol.GetAttributes().Where(static a => IsAuthorize(a.AttributeClass)))
            {
                if (PolicyOf(attribute) is { } policy)
                {
                    var location = attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? symbol.Locations.FirstOrDefault() ?? Location.None;
                    asked.Add((policy, symbol is IMethodSymbol ? type.Name + "." + symbol.Name : type.Name, type.Name, location));
                }
            }
        }
    }

    // `options.AddPolicy("Name", …)` or `builder.AddPolicy("Name", …)`, the name a constant.
    private static void CollectAddPolicy(IInvocationOperation call, ConcurrentDictionary<string, bool> registered)
    {
        if (string.Equals(call.TargetMethod.Name, "AddPolicy", StringComparison.Ordinal) &&
            call.Arguments.FirstOrDefault(static a => a.Parameter?.Ordinal == 0) is { Value.ConstantValue: { HasValue: true, Value: string name } })
        {
            registered[name] = true;
        }
    }

    private static string? PolicyOf(AttributeData attribute)
    {
        var policy = attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is string named ? named : null;
        foreach (var argument in attribute.NamedArguments.Where(static a => string.Equals(a.Key, "Policy", StringComparison.Ordinal)))
        {
            policy = argument.Value.Value as string;
        }

        return string.IsNullOrWhiteSpace(policy) ? null : policy;
    }

    private static bool IsAuthorize(INamedTypeSymbol? attribute) =>
        attribute is not null && attribute.AllInterfaces.Any(static i => string.Equals(i.ToDisplayString(), AuthorizeData, StringComparison.Ordinal));

    // RASK229: `Authorize(x, "Name")`, `Authorize<X>("Name")`, `IsAuthorized(…)`, the name no write of X.
    private static void AnalyzeCheck(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod;
        if (method.Name is not ("Authorize" or "IsAuthorized") ||
            method.TypeArguments.Length != 1 ||
            method.TypeArguments[0] is not INamedTypeSymbol aggregate ||
            !AggregateShape.IsAggregate(aggregate))
        {
            return;
        }

        var argument = call.Arguments.FirstOrDefault(static a => string.Equals(a.Parameter?.Name, OperationParameter, StringComparison.Ordinal));
        if (argument?.Value.ConstantValue is not { HasValue: true, Value: string operation })
        {
            return;
        }

        var writes = OperationGenerator.WriteNames(aggregate).ToList();
        if (!writes.Contains(operation, StringComparer.Ordinal))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask217, argument.Syntax.GetLocation(), aggregate.Name, operation, string.Join(", ", writes)));
        }
    }
}
