using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
/// Tells <c>Rask.Data.GeneratedDomainRules</c> what every aggregate and entity in the compilation is asked before a
/// save writes it: the validation attributes on its properties and its type, whether it validates itself
/// (<c>IValidatableObject</c>), its own <c>Rules()</c>, and — what its delete is asked — its <c>DeletionRules()</c>.
/// </summary>
/// <remarks>
/// <para>
/// <c>Rules()</c> and <c>DeletionRules()</c> are virtuals of Rask's <c>Entity</c> and <c>Aggregate</c> bases, overridden
/// where the entity has a rule: the base calls its own override, so the entity needs no <c>partial</c>, no accessor is
/// written and nothing is found by reflection. One left alone is not registered at all.
/// </para>
/// <para>
/// The attributes are built as a form's field builds them (<see cref="ValidationAttributeSource" />), so a save asks what
/// the form asked. A value object's own members are asked too, under their path in the row (<c>Address.Door</c>), so an
/// attribute on a value object is checked by every write that stores it — a save, a generated entry, a dry run.
/// </para>
/// </remarks>
[Generator]
public sealed class DomainRulesGenerator : IIncrementalGenerator
{
    private const string WordsType = "Rask.Core.Forms.DataAnnotationsFieldValidator";

    private const string AbsentFqn = "global::Rask.Data.CheckedProperty.Absent";

    // How deep value objects held inside value objects are followed: far past any real one, short of a cycle's end.
    private const int MaxValueObjectDepth = 8;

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
                static (ctx, _) => GetRuled(ctx))
            .Where(static entity => entity is not null)
            .Select(static (entity, _) => entity!);

        // Rask.Core's catalog words a built-in attribute's failure in the reader's language, as the generated
        // Create(model) does; an assembly without it keeps .NET's text.
        var catalog = context.CompilationProvider.Select(static (compilation, _) =>
            compilation.GetTypeByMetadataName(WordsType)?.GetMembers("Message").Length > 0);

        context.RegisterSourceOutput(
            entities.Collect().Combine(catalog), static (spc, pair) => Emit(spc, pair.Left, pair.Right));
    }

    private static Ruled? GetRuled(GeneratorSyntaxContext ctx)
    {
        if (ctx.Node is not ClassDeclarationSyntax declaration ||
            ctx.SemanticModel.GetDeclaredSymbol(declaration) is not INamedTypeSymbol symbol ||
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
        var validate = Overrides(symbol, "Rules");
        var validateDelete = Overrides(symbol, "DeletionRules");
        var selfValidating = symbol.AllInterfaces.Any(static i => SelfValidating.Contains(i.ToDisplayString(), StringComparer.Ordinal));

        if (properties.Count == 0 && typeChecks.Count == 0 && !validate && !validateDelete && !selfValidating)
        {
            return null;
        }

        return new Ruled(
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            new EquatableArray<RuledProperty>(properties),
            new EquatableArray<string>(typeChecks),
            validate,
            validateDelete);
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

    // Every property, the derived declaration first, that carries an attribute the server can run — and every member of a
    // value object it holds that does: `[Range]` on HarborAddress.Door is asked of a Harbor's Address as `Address.Door`.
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
            if (checks.Count > 0)
            {
                yield return new RuledProperty(
                    property.Name,
                    "",
                    ValidationAttributeSource.NameOf(property),
                    HeldValue(property.Type),
                    new EquatableArray<string>(checks.Select(ValidationAttributeSource.Construction)));
            }

            if (AggregateShape.ValueObjectTypeOf(property.Type) is { } valueObject)
            {
                foreach (var member in ValueObjectMembers(property.Name, property, valueObject, "", [], depth: 0))
                {
                    yield return member;
                }
            }
        }
    }

    // The members of a value object that carry an attribute, and of the value objects it holds in turn, each reached from
    // what the holding property holds. A one-value value object's member is its holder's field: a form shows `Code`, not
    // `Code.Value`. A value object on the way that is not there hands back CheckedProperty.Absent, which asks nothing.
    private static IEnumerable<RuledProperty> ValueObjectMembers(
        string holder, ISymbol heldBy, INamedTypeSymbol valueObject, string path, List<Step> steps, int depth)
    {
        if (depth > MaxValueObjectDepth || !AggregateShape.IsNameableFromGeneratedCode(valueObject) || IsFrameworkOwned(valueObject))
        {
            yield break;
        }

        var oneValue = AggregateShape.HoldsOneValue(valueObject);
        foreach (var member in AggregateShape.StoredProperties(valueObject))
        {
            if (IsFrameworkOwned(member.ContainingType))
            {
                continue;
            }

            var memberPath = oneValue ? path : Joined(path, member.Name);
            List<Step> reach = [.. steps, new Step(valueObject.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), member.Name)];

            var checks = member.GetAttributes().Where(ValidationAttributeSource.IsValidation).ToList();
            if (checks.Count > 0)
            {
                yield return new RuledProperty(
                    holder,
                    memberPath,
                    ValidationAttributeSource.NameOf(oneValue ? heldBy : member),
                    Reach(reach, HeldMember(member.Type) is { } heldValue ? (CanBeNull(member.Type) ? "?." : ".") + heldValue.Name : null),
                    new EquatableArray<string>(checks.Select(ValidationAttributeSource.Construction)));
            }

            if (AggregateShape.ValueObjectTypeOf(member.Type) is { } inner)
            {
                foreach (var nested in ValueObjectMembers(holder, member, inner, memberPath, reach, depth + 1))
                {
                    yield return nested;
                }
            }
        }
    }

    // A reference or a Nullable<T> is read on with `?.`; a plain struct with `.`, which `?.` would not compile against.
    private static bool CanBeNull(ITypeSymbol type) =>
        !type.IsValueType || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

    private static string Joined(string path, string member) => path.Length == 0 ? member : path + "." + member;

    // `static held => held is global::HarborAddress __v0 && __v0.Berth is global::HarborBerth __v1 ? (object?)__v1.Dock
    // : global::Rask.Data.CheckedProperty.Absent` — a value object on the way that is not there asks nothing; the member
    // itself may be empty, which its own attributes judge. A one-value value object at the end is asked by its value.
    private static string Reach(List<Step> steps, string? heldValue)
    {
        var s = new StringBuilder("static held => held is ").Append(steps[0].Type).Append(" __v0");
        for (var i = 1; i < steps.Count; i++)
        {
            s.Append(" && __v").Append((i - 1).ToString(CultureInfo.InvariantCulture)).Append('.').Append(steps[i - 1].Member)
                .Append(" is ").Append(steps[i].Type).Append(" __v").Append(i.ToString(CultureInfo.InvariantCulture));
        }

        var last = "__v" + (steps.Count - 1).ToString(CultureInfo.InvariantCulture) + "." + steps[steps.Count - 1].Member;
        var value = "(object?)" + last + heldValue;
        return s.Append(" ? ").Append(value).Append(" : ").Append(AbsentFqn).ToString();
    }

    // Rask's own value bases (Text, Number, …) keep their rules in their constructors, not in attributes.
    private static bool IsFrameworkOwned(INamedTypeSymbol type) =>
        type.ContainingNamespace?.ToDisplayString() is "Rask.Values" or "Rask.Data";

    // A value object of one value is checked by that value, as a form shows it: [MaxLength(5)] on a Code asks the text
    // inside, not the record.
    private static string? HeldValue(ITypeSymbol type) =>
        HeldMember(type) is { } held
            ? "static held => held is " + AggregateShape.ValueObjectTypeOf(type)!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) +
              " value ? (object?)value." + held.Name + " : null"
            : null;

    // The one member a one-value value object of this type stores, or null for any other type.
    private static IPropertySymbol? HeldMember(ITypeSymbol type) =>
        AggregateShape.ValueObjectTypeOf(type) is { } valueObject && AggregateShape.HoldsOneValue(valueObject)
            ? AggregateShape.StoredProperties(valueObject).First()
            : null;

    // `protected override … Rules()` / `DeletionRules()` on the entity or an app base of it: what the base asks. One the
    // app leaves alone asks nothing, so nothing is registered for it.
    private static bool Overrides(INamedTypeSymbol symbol, string name) =>
        AppTypes(symbol)
            .SelectMany(t => t.GetMembers(name).OfType<IMethodSymbol>())
            .Any(static m => m is { IsOverride: true, IsStatic: false, Parameters.Length: 0 });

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
            s.Append("                new global::Rask.Data.CheckedProperty(\"").Append(property.Name).Append("\", ");
            if (property.Member.Length > 0)
            {
                s.Append('"').Append(property.Member).Append("\", ");
            }

            s.Append("static () => ")
                .Append(property.Named).Append(", ").Append(property.Unwrap ?? "null");
            foreach (var check in property.Checks)
            {
                s.Append(", ").Append(check);
            }

            s.AppendLine("),");
        }

        s.AppendLine("            ],");
        s.Append("            [").Append(string.Join(", ", entity.TypeChecks)).AppendLine("],");
        s.Append("            ").Append(Rule(entity, entity.Validation, "RulesOf")).AppendLine(",");
        s.Append("            ").Append(Rule(entity, entity.DeleteValidation, "DeletionRulesOf")).AppendLine(",");
        s.Append("            ").Append(fromCatalog ? "global::" + WordsType + ".Message" : "null").AppendLine(");");
    }

    // The delegate the registry keeps: the base's own call of the override, which is protected and so needs no accessor.
    private static string Rule(Ruled entity, bool overridden, string bridge) =>
        overridden ? "static (" + entity.FullyQualifiedName + " entity) => global::Rask.Data.GeneratedDomainRules." + bridge + "(entity)" : "null";

    private sealed record Ruled(
        string FullyQualifiedName,
        EquatableArray<RuledProperty> Properties,
        EquatableArray<string> TypeChecks,
        bool Validation,
        bool DeleteValidation);

    private sealed record RuledProperty(string Name, string Member, string Named, string? Unwrap, EquatableArray<string> Checks);

    /// <summary>One step from a value object to the member it holds.</summary>
    private sealed record Step(string Type, string Member);

}
