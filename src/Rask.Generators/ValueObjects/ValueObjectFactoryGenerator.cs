using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Generators;

/// <summary>
/// Writes the generated half of a value object declared from a Rask.Values base record —
/// <c>public sealed partial record KmRange(int Start, int End) : Range(Start, End, Strict: true);</c>: <c>Create</c>,
/// <c>TryCreate</c> and <c>CreateOptional</c> over its primary constructor's parameters, and for one holding one value
/// the <c>__Problems</c> a form and a generated write ask, plus the column facets (<c>__Facets</c>) and the field shape a
/// bound control is told (<c>__Field</c>), read from the arguments it hands its base.
/// </summary>
/// <remarks>
/// <para>
/// No rule is written here: every member makes the value through its constructor, which checks them, and reads the
/// answer — inside an attempt (<c>GeneratedValueRules.Attempt</c>) for the ones that must not throw.
/// </para>
/// </remarks>
[Generator]
public sealed partial class ValueObjectFactoryGenerator : IIncrementalGenerator
{
    /// <summary>RASK129: A value object declared from a base record is not 'sealed partial'.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public record ProductName(string Value) : Text(Value, MaxLength: 200);   // RASK129
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask129 = new(
        "RASK129",
        "A value object declared from a base record is not 'sealed partial'",
        "'{0}' is declared from Rask.Values.{1}, so it must be {2} — Rask writes its other half",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A record deriving from Value, Text, Number, Integer, Day, Moment, Range, DateRange or FileValue gets Create, TryCreate and "
                     + "CreateOptional generated into it, so it has to be partial; and it is the value itself, never a "
                     + "base for another, so it has to be sealed. A type it is nested in has to be partial too.",
        helpLinkUri: DiagnosticHelp.Link("RASK129"));

    private const string Rules = "global::Rask.Values.GeneratedValueRules";
    private const string ProblemType = "global::Rask.Values.Problem";
    private const string ProblemList = "global::System.Collections.Generic.IReadOnlyList<" + ProblemType + ">";
    private const string Messages = "global::System.Collections.Generic.IReadOnlyList<string>";
    private const string Hidden = "    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]";

    private static readonly SymbolDisplayFormat TypeFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var values = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is RecordDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, token) => Describe(ctx, token))
            .Where(static value => value is not null)
            .Select(static (value, _) => value!);

        context.RegisterSourceOutput(values.Collect(), static (spc, all) => Emit(spc, all));
        context.RegisterSourceOutput(
            values.Collect().Combine(context.CompilationProvider.Select(static (c, _) => c.AssemblyName ?? "")),
            static (spc, pair) => EmitFields(spc, pair.Left, pair.Right));

    }

    private static ValueObject? Describe(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        var node = (RecordDeclarationSyntax)ctx.Node;
        if (ctx.SemanticModel.GetDeclaredSymbol(node, token) is not INamedTypeSymbol type ||
            AggregateShape.DeclaredValueBaseOf(type) is not { } valueBase ||
            IsRaskValueBase(type) ||
            !IsPrimaryDeclaration(type, node))
        {
            return null;
        }

        var containers = new List<string>();
        var heldBase = IsRaskHeldBase(type);
        var problem = IsRaskDateRange(type) || heldBase ? null : Lacks(type);
        for (var outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
        {
            if (!IsPartial(outer))
            {
                problem ??= "partial, and so must '" + outer.Name + "', which it is nested in";
            }

            containers.Insert(0, "partial " + Keyword(outer) + " " + outer.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
        }

        return new ValueObject(
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            type.Name,
            type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : "",
            valueBase,
            AggregateShape.TextKindOf(type),
            new EquatableArray<string>([.. containers]),
            type.IsGenericType,
            ParametersOf(type, heldBase, ctx.SemanticModel, node, token),
            KindFacets(AggregateShape.TextKindOf(type), ReadFacets(ctx.SemanticModel, node, token)),
            ReadShape(ctx.SemanticModel, node, token),
            DateRangeShape.Of(type, node),
            ctx.SemanticModel.Compilation.GetTypeByMetadataName("Rask.Core.Forms.FieldShape") is not null,
            DeclaresToString(type),
            DeclaresParse(type),
            DeclaresFromLocal(type),
            DeclaresNormalize(type),
            DeclaresContains(type),
            ValueObjectJson.Of(type),
            heldBase || IsOrdered(type, node.ParameterList, ctx.SemanticModel, token),
            type.IsReferenceType && IsReachable(type),
            problem,
            SymbolLocation.From(type),
            HeldBaseOf(type, heldBase));
    }

    // What every generated member takes: a date range's two ends, Moment's or Day's one value, or the primary constructor's.
    private static EquatableArray<Parameter> ParametersOf(
        INamedTypeSymbol type, bool heldBase, SemanticModel model, RecordDeclarationSyntax node, CancellationToken token)
    {
        if (AggregateShape.IsDateRange(type))
        {
            return DateRangeShape.Parameters;
        }

        return heldBase ? HeldBaseParameters(type.Name) : ReadParameters(model, node, token);
    }

    private static HeldBase HeldBaseOf(INamedTypeSymbol type, bool heldBase)
    {
        if (heldBase)
        {
            return HeldBase.Itself;
        }

        return RaskHeldBaseOf(type) is not null ? HeldBase.Derived : HeldBase.None;
    }

    // Rask's Moment and Day are value objects themselves — held as they are (`public Moment CreatedAt { get; }`) — and
    // bases an app's own derive from with rules of their own, as DateRange is. Their generated half is written here too,
    // over the one value each holds, and a record declared from one hides each of its static members it shares by
    // signature, `new`.
    private static bool IsRaskHeldBase(INamedTypeSymbol type) => AggregateShape.IsRaskHeldBase(type);

    // The Moment or Day of Rask's a record is declared from, or null.
    private static INamedTypeSymbol? RaskHeldBaseOf(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (IsRaskHeldBase(current))
            {
                return current;
            }
        }

        return null;
    }

    // The one value Moment or Day holds, as a positional parameter of its would be: a DateTime or a DateOnly, `Value`.
    private static EquatableArray<Parameter> HeldBaseParameters(string name) =>
        string.Equals(name, "Moment", System.StringComparison.Ordinal)
            ? new EquatableArray<Parameter>([new Parameter("Value", "global::System.DateTime", "global::System.DateTime?", false, true, false, true, "yyyy-MM-ddTHH:mm:ss")])
            : new EquatableArray<Parameter>([new Parameter("Value", DateOnlyType, DateOnlyType + "?", false, true, false, true, "yyyy-MM-dd")]);

    /// <summary>Whether a value object is Rask's Moment or Day itself, one declared from either, or neither.</summary>
    private enum HeldBase
    {
        None,
        Itself,
        Derived,
    }

    // The bases themselves — Text, Email, Range in Rask.Values — are declared from Value too, and are abstract on
    // purpose: this generator runs on Rask.Core as well, and writes nothing for them.
    private static bool IsRaskValueBase(INamedTypeSymbol type) =>
        type.IsAbstract &&
        string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Values", System.StringComparison.Ordinal);

    // A text that tidies itself: the record, or an app's own base between it and the framework's, overrides Normalize.
    private static bool DeclaresNormalize(INamedTypeSymbol type)
    {
        for (var current = type; current is not null && !IsRaskValueBase(current); current = current.BaseType)
        {
            if (current.GetMembers("Normalize").OfType<IMethodSymbol>().Any(static m => m is { IsOverride: true, Parameters.Length: 1 }))
            {
                return true;
            }
        }

        return false;
    }

    // One declaration speaks for a partial record: the one with the primary constructor, else the first.
    private static bool IsPrimaryDeclaration(INamedTypeSymbol type, RecordDeclarationSyntax node)
    {
        var declarations = type.DeclaringSyntaxReferences.Select(static r => r.GetSyntax()).OfType<RecordDeclarationSyntax>().ToList();
        var primary = declarations.Find(static d => d.ParameterList is not null) ?? declarations.FirstOrDefault();
        return primary is not null && primary.SyntaxTree == node.SyntaxTree && primary.Span == node.Span;
    }

    private static EquatableArray<Parameter> ReadParameters(SemanticModel model, RecordDeclarationSyntax node, CancellationToken token)
    {
        if (node.ParameterList is not { } list)
        {
            return new EquatableArray<Parameter>([]);
        }

        var parameters = new List<Parameter>();
        foreach (var syntax in list.Parameters)
        {
            if (model.GetDeclaredSymbol(syntax, token) is not { } parameter)
            {
                continue;
            }

            var declared = parameter.Type;
            var nullable = declared.NullableAnnotation == NullableAnnotation.Annotated ||
                           declared.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
            parameters.Add(new Parameter(
                parameter.Name,
                declared.ToDisplayString(TypeFormat),
                NullableForm(declared, nullable),
                declared.SpecialType == SpecialType.System_String,
                declared.IsValueType,
                nullable,
                IsFormattable(declared),
                IsoFormat(declared)));
        }

        return new EquatableArray<Parameter>([.. parameters]);
    }

    // The type CreateOptional takes the parameter as: itself when it may already be null, else its nullable form.
    private static string NullableForm(ITypeSymbol declared, bool nullable)
    {
        if (nullable)
        {
            return declared.ToDisplayString(TypeFormat);
        }

        return declared.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(TypeFormat) + "?";
    }

    // The column facets the record hands its base — `Text(Value, MaxLength: Limits.Name)` — as constants, read
    // here so the column is shaped without building an instance (which would check its rules).
    private static ColumnFacets ReadFacets(SemanticModel model, RecordDeclarationSyntax node, CancellationToken token)
    {
        int? maxLength = null, precision = null, scale = null;
        foreach (var (name, constant) in BaseArguments(model, node, token))
        {
            if (constant is not int value)
            {
                continue;
            }

            switch (name)
            {
                case "MaxLength" when value > 0:
                    maxLength = value;
                    break;
                case "Precision":
                    precision = value;
                    break;
                case "Scale":
                    scale = value;
                    break;
            }
        }

        return new ColumnFacets(maxLength, precision, scale);
    }

    // A kind of text kept in a form of its own sets its column's length, which no argument declares: a tax number is its
    // country and its national number, 15 characters at most (a Romanian CNP), so 16; an IBAN is 34 at most (ISO 13616).
    private static ColumnFacets KindFacets(string? textKind, ColumnFacets declared) =>
        textKind switch
        {
            "TaxNumber" => declared with { MaxLength = 16 },
            "Iban" => declared with { MaxLength = 34 },
            _ => declared,
        };

    // What the record hands its base, as constants by parameter name: the base constructor's own defaults first —
    // `Email(Value)` is 254 characters at most without saying so — then each argument the record writes, which wins.
    private static List<(string Name, object Value)> BaseArguments(SemanticModel model, RecordDeclarationSyntax node, CancellationToken token)
    {
        var call = node.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>().FirstOrDefault();
        if (call is null || model.GetSymbolInfo(call, token).Symbol is not IMethodSymbol constructor)
        {
            return [];
        }

        var given = new Dictionary<string, object>(System.StringComparer.Ordinal);
        foreach (var parameter in constructor.Parameters)
        {
            if (parameter is { HasExplicitDefaultValue: true, ExplicitDefaultValue: { } fallback })
            {
                given[parameter.Name] = fallback;
            }
        }

        for (var i = 0; i < call.ArgumentList.Arguments.Count; i++)
        {
            var argument = call.ArgumentList.Arguments[i];
            var name = argument.NameColon?.Name.Identifier.ValueText ??
                       (i < constructor.Parameters.Length ? constructor.Parameters[i].Name : null);
            var constant = model.GetConstantValue(argument.Expression, token);
            if (name is null)
            {
                continue;
            }

            if (constant is { HasValue: true, Value: { } value })
            {
                given[name] = value;
            }
            else
            {
                given.Remove(name);
            }
        }

        return [.. given.Select(static g => (g.Key, g.Value))];
    }

    // What the declaration lacks, in the words of the message: "sealed partial", "sealed" or "partial".
    private static string? Lacks(INamedTypeSymbol type)
    {
        var isPartial = IsPartial(type);
        if (type.IsSealed && isPartial)
        {
            return null;
        }

        if (type.IsSealed)
        {
            return "partial";
        }

        return isPartial ? "sealed" : "sealed partial";
    }

    private static bool IsPartial(INamedTypeSymbol type) =>
        type.DeclaringSyntaxReferences.Length > 0 &&
        type.DeclaringSyntaxReferences.All(static r =>
            r.GetSyntax() is TypeDeclarationSyntax declaration && declaration.Modifiers.Any(SyntaxKind.PartialKeyword));

    private static string Keyword(INamedTypeSymbol type) =>
        type switch
        {
            { IsRecord: true, IsValueType: true } => "record struct",
            { IsRecord: true } => "record",
            { TypeKind: TypeKind.Struct } => "struct",
            { TypeKind: TypeKind.Interface } => "interface",
            _ => "class",
        };

    private static void Emit(SourceProductionContext context, ImmutableArray<ValueObject> all)
    {
        foreach (var value in all.Distinct().OrderBy(static v => v.FullyQualifiedName, System.StringComparer.Ordinal))
        {
            if (value.Problem is { } problem)
            {
                context.ReportDiagnostic(Diagnostic.Create(Rask129, value.Location?.ToLocation(), value.Name, value.TextKind ?? value.ValueBase, "'" + problem + "'"));
                continue;
            }

            if (value.Generic || value.Parameters.Count == 0)
            {
                continue;
            }

            context.AddSource(
                value.FullyQualifiedName.Replace("global::", "").Replace('<', '_').Replace('>', '_') + ".Value.g.cs",
                SourceText.From(Render(value), Encoding.UTF8));
        }
    }

    /// <summary>One primary-constructor parameter, as the generated members take it.</summary>
    private sealed record Parameter(
        string Name, string Type, string OptionalType, bool IsText, bool IsValueType, bool Nullable, bool Formattable, string? Iso = null);

    /// <summary>The column facets a value object declares, as constants; null where it declares none.</summary>
    private sealed record ColumnFacets(int? MaxLength, int? Precision, int? Scale);

    private sealed record ValueObject(
        string FullyQualifiedName,
        string Name,
        string Namespace,
        string ValueBase,
        string? TextKind,
        EquatableArray<string> Containers,
        bool Generic,
        EquatableArray<Parameter> Parameters,
        ColumnFacets Facets,
        ShapeFacets Shape,
        DateRangeShape? DateRange,
        bool HasFieldSeam,
        bool OwnToString,
        bool OwnParse,
        bool OwnFromLocal,
        bool Normalizes,
        bool OwnContains,
        BareJson? Json,
        bool Ordered,
        bool Registrable,
        string? Problem,
        SymbolLocation? Location,
        HeldBase Held = HeldBase.None)
    {
        /// <summary>
        ///     Holds one value — Text, Number, Integer, Day, Moment or FileValue over one parameter, or Value over one member — which
        ///     forms ask directly.
        /// </summary>
        public bool OneValue => ValueBase is "Text" or "Number" or "Integer" or "Day" or "Moment" or "FileValue" or "Value" && Parameters.Count == 1;

        /// <summary>
        ///     A form's model may hold it as it is: one value, a class a top-level type of the assembly can name, written
        ///     out — its own field registered by the module initializer (<see cref="EmitFields" />).
        /// </summary>
        public bool HeldByForms => OneValue && Registrable && !Generic && Problem is null;

        /// <summary>
        ///     A form's model may hold it as it is and bind its members one at a time: several values, declared from Value or
        ///     Range, a class a top-level type of the assembly can name — its draft written into it (<c>__Draft</c>) and
        ///     registered by the module initializer.
        /// </summary>
        public bool GroupedByForms =>
            ValueBase is "Value" or "Range" or "DateRange" && Parameters.Count > 1 && Registrable && !Generic && Problem is null;
    }
}
