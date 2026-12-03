using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
/// Tells <c>Rask.Data.GeneratedDomainRules</c> what every aggregate and entity in the compilation is asked before a
/// save writes it: the validation attributes on its properties and its type, whether it validates itself
/// (<c>IValidatableObject</c>), its own <c>Saving()</c>, an aggregate's <c>Creating()</c> and <c>Updating(changed)</c>, and —
/// what its delete is asked — its <c>Deleting()</c>.
/// </summary>
/// <remarks>
/// <para>
/// <c>Saving()</c>, <c>Creating()</c>, <c>Updating(changed)</c> and <c>Deleting()</c> are virtuals of Rask's <c>Entity</c> and
/// <c>Aggregate</c> bases, overridden
/// where the entity has a rule: the base calls its own override, so the entity needs no <c>partial</c>, no accessor is
/// written and nothing is found by reflection. One left alone is not registered at all.
/// </para>
/// <para>
/// The attributes are built exactly as the generated form model's write builds them
/// (<see cref="ValidationAttributeSource" />), so a save and a <c>Create(model)</c> ask the same thing.
/// </para>
/// </remarks>
[Generator]
public sealed class DomainRulesGenerator : IIncrementalGenerator
{
    private const string WordsType = "Rask.Core.Forms.DataAnnotationsFieldValidator";

    private static readonly string[] SelfValidating =
    [
        "System.ComponentModel.DataAnnotations.IValidatableObject",
        "System.ComponentModel.DataAnnotations.IAsyncValidatableObject",
    ];

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var entities = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, ct) => GetRuled(ctx, ct))
            .Where(static entity => entity is not null)
            .Select(static (entity, _) => entity!);

        // Rask.Core's catalog words a built-in attribute's failure in the reader's language, as the generated
        // Create(model) does; an assembly without it keeps .NET's text.
        var catalog = context.CompilationProvider.Select(static (compilation, _) =>
            compilation.GetTypeByMetadataName(WordsType)?.GetMembers("Message").Length > 0);

        context.RegisterSourceOutput(
            entities.Collect().Combine(catalog), static (spc, pair) => Emit(spc, pair.Left, pair.Right));
    }

    private static Ruled? GetRuled(GeneratorSyntaxContext ctx, CancellationToken cancellationToken)
    {
        if (ctx.Node is not ClassDeclarationSyntax declaration ||
            ctx.SemanticModel.GetDeclaredSymbol(declaration, cancellationToken) is not INamedTypeSymbol symbol ||
            !AggregateShape.IsMappedEntity(symbol) ||
            !AggregateShape.IsNameableFromGeneratedCode(symbol))
        {
            return null;
        }

        var properties = CheckedProperties(symbol).ToList();
        var typeChecks = AppTypes(symbol)
            .SelectMany(static t => t.GetAttributes())
            .Where(ValidationAttributeSource.IsValidation)
            .Select(ValidationAttributeSource.Construction)
            .ToList();
        var saving = Overrides(symbol, "Saving", 0);
        var creating = Overrides(symbol, "Creating", 0);
        var updating = Overrides(symbol, "Updating", 1);
        var deleting = Overrides(symbol, "Deleting", 0);
        var selfValidating = symbol.AllInterfaces.Any(static i => SelfValidating.Contains(i.ToDisplayString(), StringComparer.Ordinal));

        if (properties.Count == 0 && typeChecks.Count == 0 && !saving && !creating && !updating && !deleting && !selfValidating)
        {
            return null;
        }

        return new Ruled(
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            new EquatableArray<RuledProperty>(properties),
            new EquatableArray<string>(typeChecks),
            saving,
            creating,
            updating,
            deleting,
            deleting && IsQueryShapedDeletion(symbol, ctx.SemanticModel, cancellationToken));
    }

    // The entity and the app's own bases it derives from — never Rask.Data's, whose members are the framework's.
    private static IEnumerable<INamedTypeSymbol> AppTypes(INamedTypeSymbol symbol)
    {
        for (var current = symbol;
             current is not null && current.SpecialType != SpecialType.System_Object &&
             !string.Equals(current.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal);
             current = current.BaseType)
        {
            yield return current;
        }
    }

    // Every property, the derived declaration first, that carries an attribute the server can run.
    private static IEnumerable<RuledProperty> CheckedProperties(INamedTypeSymbol symbol)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in AppTypes(symbol).SelectMany(static t => t.GetMembers()).OfType<IPropertySymbol>())
        {
            if (property.IsStatic || property.IsIndexer || !seen.Add(property.Name))
            {
                continue;
            }

            var checks = property.GetAttributes().Where(ValidationAttributeSource.IsValidation).ToList();
            if (checks.Count == 0)
            {
                continue;
            }

            yield return new RuledProperty(
                property.Name,
                ValidationAttributeSource.NameOf(property),
                HeldValue(property.Type),
                new EquatableArray<string>(checks.Select(ValidationAttributeSource.Construction)));
        }
    }

    // A value object of one value is checked by that value, as its form model carries it: [MaxLength(5)] on a Code asks
    // the text inside, not the record.
    private static string? HeldValue(ITypeSymbol type)
    {
        if (AggregateShape.ValueObjectTypeOf(type) is not { } valueObject || !AggregateShape.HoldsOneValue(valueObject))
        {
            return null;
        }

        var held = AggregateShape.StoredProperties(valueObject).First();
        return "static held => held is " + valueObject.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) +
               " value ? (object?)value." + held.Name + " : null";
    }

    // `protected override … Saving()` / `Creating()` / `Updating(changed)` / `Deleting()` on the entity or an app base of it:
    // what the base asks. One the app leaves alone asks nothing, so nothing is registered for it.
    private static bool Overrides(INamedTypeSymbol symbol, string name, int parameters) =>
        AppTypes(symbol)
            .SelectMany(t => t.GetMembers(name).OfType<IMethodSymbol>())
            .Any(m => m is { IsOverride: true, IsStatic: false, OverriddenMethod: not null } && m.Parameters.Length == parameters);

    // The delete rule in effect — the nearest override, on the entity or an app base — is nothing but Problem.When(…),
    // read where this declaration's semantic model can see it; anything else is asked of each row as it is loaded.
    private static bool IsQueryShapedDeletion(INamedTypeSymbol symbol, SemanticModel model, CancellationToken cancellationToken)
    {
        var nearest = AppTypes(symbol)
            .Select(t => t.GetMembers().OfType<IMethodSymbol>()
                .FirstOrDefault(m => m is { IsOverride: true, IsStatic: false, Parameters.Length: 0 } &&
                                     QueryShapedRulesShape.DeleteRuleNames.Contains(m.Name, StringComparer.Ordinal)))
            .FirstOrDefault(static m => m is not null);
        return nearest?.DeclaringSyntaxReferences is { Length: 1 } references &&
               references[0].SyntaxTree == model.SyntaxTree &&
               references[0].GetSyntax(cancellationToken) is MethodDeclarationSyntax declaration &&
               QueryShapedRulesShape.IsQueryShaped(declaration, model, cancellationToken);
    }

    private static void Emit(SourceProductionContext context, ImmutableArray<Ruled> candidates, bool fromCatalog)
    {
        if (candidates.IsDefaultOrEmpty)
        {
            return;
        }

        // Distinct because a partial entity contributes one candidate per declaration with a base list.
        var ruled = candidates.Distinct().OrderBy(static r => r.FullyQualifiedName, StringComparer.Ordinal).ToList();
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        s.AppendLine();
        s.AppendLine("namespace Rask.Data.Generated;");
        s.AppendLine();
        s.AppendLine("/// <summary>What this assembly's aggregates and entities are asked before a save writes them.</summary>");
        s.AppendLine("file static class __RaskDomainRules");
        s.AppendLine("{");
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.AppendLine("    internal static void Initialize()");
        s.AppendLine("    {");

        for (var i = 0; i < ruled.Count; i++)
        {
            AppendAdd(s, ruled[i], fromCatalog);
        }

        s.AppendLine("    }");
        s.AppendLine("}");

        context.AddSource("__RaskDomainRules.g.cs", SourceText.From(s.ToString(), Encoding.UTF8));
    }

    private static void AppendAdd(StringBuilder s, Ruled entity, bool fromCatalog)
    {
        s.Append("        global::Rask.Data.GeneratedDomainRules.Add<").Append(entity.FullyQualifiedName).AppendLine(">(");
        s.AppendLine("            [");
        foreach (var property in entity.Properties)
        {
            s.Append("                new global::Rask.Data.CheckedProperty(\"").Append(property.Name).Append("\", static () => ")
                .Append(property.Named).Append(", ").Append(property.Unwrap ?? "null");
            foreach (var check in property.Checks)
            {
                s.Append(", ").Append(check);
            }

            s.AppendLine("),");
        }

        s.AppendLine("            ],");
        s.Append("            [").Append(string.Join(", ", entity.TypeChecks)).AppendLine("],");
        s.Append("            ").Append(Rule(entity, entity.Saving, "SavingOf")).AppendLine(",");
        s.Append("            ").Append(Rule(entity, entity.Creating, "CreatingOf")).AppendLine(",");
        s.Append("            ").Append(entity.Updating
            ? "static (" + entity.FullyQualifiedName + " entity, global::Rask.Data.Changes changed) => global::Rask.Data.GeneratedDomainRules.UpdatingOf(entity, changed)"
            : "null").AppendLine(",");
        s.Append("            ").Append(Rule(entity, entity.Deleting, "DeletingOf")).AppendLine(",");
        s.Append("            ").Append(fromCatalog ? "global::" + WordsType + ".Message" : "null").AppendLine(");");
        if (entity.QueryShapedDeletion)
        {
            s.Append("        global::Rask.Data.GeneratedDomainRules.QueryShapedDeletionRules<").Append(entity.FullyQualifiedName).AppendLine(">();");
        }
    }

    // The delegate the registry keeps: the base's own call of the override, which is protected and so needs no accessor.
    private static string Rule(Ruled entity, bool overridden, string bridge) =>
        overridden ? "static (" + entity.FullyQualifiedName + " entity) => global::Rask.Data.GeneratedDomainRules." + bridge + "(entity)" : "null";

    private sealed record Ruled(
        string FullyQualifiedName,
        EquatableArray<RuledProperty> Properties,
        EquatableArray<string> TypeChecks,
        bool Saving,
        bool Creating,
        bool Updating,
        bool Deleting,
        bool QueryShapedDeletion);

    private sealed record RuledProperty(string Name, string Named, string? Unwrap, EquatableArray<string> Checks);

}
