using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK199 — a property or a field starts as <c>= null!</c> (or <c>= default!</c>): a value said to be there that
///     is not.
/// </summary>
/// <remarks>
///     <para>
///         On a member of a Rask domain type that EF Core materializes and its factories set
///         (<see cref="FactorySetMembers.IsMember" />) the initializer says nothing: CS8618 is suppressed there
///         (RASKSUP004) and RASK198 checks every factory sets it — the fix deletes it. Anywhere else nothing is
///         suppressed, and the fixes say what is true instead: <c>required</c>, where the setter is as visible as the
///         type; nullable (<c>?</c>); a positional record, for a plain holder of data (<see cref="RecordShape" />); and
///         a real default (<c>""</c>, <c>[]</c>) on an options class.
///     </para>
///     <para>
///         On a component a non-nullable prop with no initializer is a required chain step (RASK001): a
///         <c>[RouteParam]</c>, <c>[QueryParam]</c> or <c>[SkipFactory]</c> one loses its <c>= null!</c> (the router or
///         the component fills it; RASKSUP004 answers CS8618, and the chain keeps a router-filled one optional), and any
///         other is told to be nullable — an optional step. A warning; an error under <c>&lt;RaskStrict&gt;</c>.
///         Generated code is left alone.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NullForgivenInitializerAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK199";

    /// <summary>The property bag key listing the fixes that apply, comma-separated.</summary>
    public const string FixProperty = "Fix";

    /// <summary>The fix deleting the initializer, for a member CS8618 is suppressed on.</summary>
    public const string Remove = "Remove";

    /// <summary>The fix marking the member <c>required</c>.</summary>
    public const string Required = "Required";

    /// <summary>The fix making the member nullable.</summary>
    public const string Nullable = "Nullable";

    /// <summary>The fix making the plain class a positional record.</summary>
    public const string Record = "Record";

    /// <summary>The fix giving an options member <c>""</c>.</summary>
    public const string EmptyText = "EmptyText";

    /// <summary>The fix giving an options member <c>[]</c>.</summary>
    public const string EmptyCollection = "EmptyCollection";

    private const string OptionsSuffix = "Options";

    /// <summary>A member starts as null!: '{0}' on '{1}' {2}.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class OrderLine : Entity<Guid>
    /// {
    ///     public string Sku { get; private set; } = null!;   // RASK199
    ///
    ///     public static OrderLine For(string sku) => new() { Sku = sku };
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class OrderLine : Entity<Guid>
    /// {
    ///     public string Sku { get; private set; }
    ///
    ///     public static OrderLine For(string sku) => new() { Sku = sku };
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A member starts as null!",
        "'{0}' on '{1}' {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "'= null!' says a value is there when it is not. A non-nullable member of an aggregate, an entity or "
                     + "a value-object class with a private or init setter needs none: Rask suppresses CS8618 on it, since "
                     + "EF Core sets it on a load, and RASK198 checks every factory sets it. Anywhere else, say what is "
                     + "true: 'required', nullable ('?'), a positional record, or a real default. A warning; an error under "
                     + "<RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            var holders = new Holders(start.Compilation);
            var component = start.Compilation.GetTypeByMetadataName("Rask.Core.Component");
            start.RegisterSyntaxNodeAction(c => AnalyzeProperty(c, holders, component), SyntaxKind.PropertyDeclaration);
            start.RegisterSyntaxNodeAction(AnalyzeField, SyntaxKind.FieldDeclaration);
        });
    }

    private static void AnalyzeProperty(SyntaxNodeAnalysisContext context, Holders holders, INamedTypeSymbol? component)
    {
        var declaration = (PropertyDeclarationSyntax)context.Node;
        if (declaration.Initializer is not { } initializer || !FactorySetMembers.IsNullForgiven(initializer.Value) ||
            context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { } property ||
            !SaysNull(property.Type))
        {
            return;
        }

        if (IsComponent(property.ContainingType, component))
        {
            AnalyzeComponentProperty(context, initializer, property);
            return;
        }

        if (FactorySetMembers.IsMember(property, holders, context.CancellationToken))
        {
            Report(context, initializer, property, [Remove], IsLoaded(property, holders)
                ? "needs no '= null!': EF Core loads it and every factory sets it (RASK198) — remove it"
                : "needs no '= null!': a value object starts empty, and a form never submits it unset — remove it");
            return;
        }

        if (LifecycleSetMembers.SetBy(property, context.CancellationToken) is { } setup)
        {
            Report(context, initializer, property, [Remove], $"needs no '= null!': {setup} sets it before anything reads it — remove it");
            return;
        }

        var fixes = new List<string>();
        if (IsOptions(property.ContainingType))
        {
            fixes.AddRange(Defaults(property.Type));
            fixes.Add(Nullable);
            Report(context, initializer, property, fixes,
                "starts as '= null!', a value said to be there that is not — give it a real default, or make it nullable ('?')");
            return;
        }

        if (RecordShape.Fits(property.ContainingType, context.CancellationToken))
        {
            fixes.Add(Record);
        }

        if (CanBeRequired(property, property.SetMethod))
        {
            fixes.Add(Required);
        }

        fixes.Add(Nullable);
        Report(context, initializer, property, fixes, fixes.Contains(Required)
            ? "starts as '= null!', a value said to be there that is not — make it 'required', or nullable ('?')"
            : "starts as '= null!', a value said to be there that is not — make it nullable ('?'), or set it in a constructor");
    }

    // On a component a non-nullable prop with no initializer is a REQUIRED chain step (RASK001), so only one the router
    // or the component fills loses its `= null!`; any other is an optional step, which `?` says.
    private static void AnalyzeComponentProperty(SyntaxNodeAnalysisContext context, EqualsValueClauseSyntax initializer, IPropertySymbol property)
    {
        if (ComponentFilledProperty.IsFilled(property))
        {
            Report(context, initializer, property, [Remove],
                "needs no '= null!': the router or the component fills it, and the chain leaves it optional — remove it");
            return;
        }

        Report(context, initializer, property, [Nullable],
            "starts as '= null!', a value said to be there that is not — make it nullable ('?'), an optional chain step, or drop the initializer to make it a required one");
    }

    /// <summary>Whether <paramref name="type" /> is a Rask component.</summary>
    public static bool IsComponent(INamedTypeSymbol type, INamedTypeSymbol? component) => DerivesFrom(type, component);

    private static void AnalyzeField(SyntaxNodeAnalysisContext context)
    {
        var declaration = (FieldDeclarationSyntax)context.Node;
        if (declaration.Modifiers.Any(SyntaxKind.ConstKeyword))
        {
            return;
        }

        foreach (var variable in declaration.Declaration.Variables)
        {
            if (variable.Initializer is not { } initializer || !FactorySetMembers.IsNullForgiven(initializer.Value) ||
                context.SemanticModel.GetDeclaredSymbol(variable, context.CancellationToken) is not IFieldSymbol field ||
                !SaysNull(field.Type))
            {
                continue;
            }

            if (declaration.Declaration.Variables.Count == 1 && LifecycleSetMembers.SetBy(field, context.CancellationToken) is { } setup)
            {
                Report(context, initializer, field, [Remove], $"needs no '= null!': {setup} sets it before anything reads it — remove it");
                continue;
            }

            var fixes = new List<string>();
            if (declaration.Declaration.Variables.Count == 1 && !field.IsReadOnly && !field.IsStatic && IsAsVisibleAsType(field.DeclaredAccessibility, field.ContainingType))
            {
                fixes.Add(Required);
            }

            if (declaration.Declaration.Variables.Count == 1)
            {
                fixes.Add(Nullable);
            }

            Report(context, initializer, field, fixes, fixes.Contains(Required)
                ? "starts as '= null!', a value said to be there that is not — make it 'required', or nullable ('?')"
                : "starts as '= null!', a value said to be there that is not — make it nullable ('?'), or set it in a constructor");
        }
    }

    private static void Report(SyntaxNodeAnalysisContext context, EqualsValueClauseSyntax initializer, ISymbol member, IEnumerable<string> fixes, string says) =>
        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            initializer.GetLocation(),
            ImmutableDictionary<string, string?>.Empty.Add(FixProperty, string.Join(",", fixes)),
            member.Name,
            member.ContainingType.Name,
            says));

    // A member of a domain type that only the type sets, which EF Core loads: what RASK198 checks.
    private static bool IsLoaded(IPropertySymbol property, Holders holders) =>
        property.SetMethod is { } setter && (setter.IsInitOnly || setter.DeclaredAccessibility == Accessibility.Private) &&
        holders.Contains(property.ContainingType);

    // `required` needs a setter as visible as the type: `public string Plate { get; set; }` on a public type, never a
    // `private set` there, and never a static or a get-only one.
    private static bool CanBeRequired(IPropertySymbol property, IMethodSymbol? setter) =>
        property is { IsStatic: false, IsAbstract: false, IsOverride: false, ExplicitInterfaceImplementations.Length: 0 } &&
        setter is not null &&
        setter.DeclaredAccessibility == property.DeclaredAccessibility &&
        IsAsVisibleAsType(property.DeclaredAccessibility, property.ContainingType);

    private static bool IsAsVisibleAsType(Accessibility member, INamedTypeSymbol type)
    {
        var least = Accessibility.Public;
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (Rank(current.DeclaredAccessibility) < Rank(least))
            {
                least = current.DeclaredAccessibility;
            }
        }

        return Rank(member) >= Rank(least);
    }

    private static int Rank(Accessibility accessibility) => accessibility switch
    {
        Accessibility.Public => 4,
        Accessibility.ProtectedOrInternal => 3,
        Accessibility.Internal => 2,
        Accessibility.Protected or Accessibility.ProtectedAndInternal => 1,
        _ => 0,
    };

    // An options class, bound from configuration: named so, and made by the binder through its parameterless constructor.
    private static bool IsOptions(INamedTypeSymbol type) =>
        type.Name.EndsWith(OptionsSuffix, StringComparison.Ordinal) &&
        type.InstanceConstructors.Any(static c => c is { Parameters.Length: 0, DeclaredAccessibility: Accessibility.Public });

    // The defaults a type obviously allows: "" for a text, [] for a list, an array or a set.
    private static IEnumerable<string> Defaults(ITypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_String)
        {
            yield return EmptyText;
        }
        else if (type is IArrayTypeSymbol ||
                 type is INamedTypeSymbol { IsGenericType: true, Arity: 1 } generic &&
                 generic.ContainingNamespace?.ToDisplayString() is "System.Collections.Generic" &&
                 generic.Name is "List" or "IList" or "IReadOnlyList" or "ICollection" or "IReadOnlyCollection" or "IEnumerable" or "HashSet" or "ISet")
        {
            yield return EmptyCollection;
        }
    }

    // A non-nullable reference, where `null!` hides a null; a value type's `default!` is only its default.
    private static bool SaysNull(ITypeSymbol type) =>
        type is { IsReferenceType: true, NullableAnnotation: not NullableAnnotation.Annotated } or ITypeParameterSymbol { NullableAnnotation: not NullableAnnotation.Annotated };

    private static bool DerivesFrom(INamedTypeSymbol type, INamedTypeSymbol? baseType)
    {
        for (var current = type.BaseType; baseType is not null && current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
            {
                return true;
            }
        }

        return false;
    }
}
