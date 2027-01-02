using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;
using static Rask.Batteries.Generators.Analyzers.ConfigureCalls;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK169 — a <c>HasMaxLength(n)</c> or <c>HasPrecision(p, s)</c> in <c>Configure</c> gives a value object's column
///     a size the value object does not declare: the size belongs in the value object, said once, and its rule, its
///     form field and every column of it follow. RASK151 — the columns of one value object are given different sizes:
///     those are two values, and want a type each.
/// </summary>
/// <remarks>
///     Both are decided over the whole compilation, since a size moved into the value object reaches every column of
///     it: RASK169 is reported only when every column of the value object — each property of that type an entity or a
///     value object of several values holds — is given the same size, so moving it changes no column, and no migration
///     follows. Only constant sizes are compared; a value object with any other is left alone.
/// </remarks>
[DiagnosticAnalyzer(Microsoft.CodeAnalysis.LanguageNames.CSharp)]
public sealed class ValueObjectFacetOwnerAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The value object's metadata name, in the diagnostic's properties.</summary>
    public const string ValueObjectKey = "ValueObject";

    /// <summary>The suffix of a property that names the constant a size was given as (<c>MaxLength.Constant</c>).</summary>
    public const string ConstantSuffix = ".Constant";

    private const string MaxLength = "MaxLength";
    private const string Precision = "Precision";
    private const string Scale = "Scale";

    // EF Core's own precision for a decimal column, which Rask keeps when a value object declares only its scale.
    private const int DefaultPrecision = 18;

    /// <summary>RASK169: A column's size belongs in its value object.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial record ProductName(string Value) : Text(Value);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<Product> b) => b.Property(p => p.Name).HasMaxLength(100);   // RASK169
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask169 = new(
        "RASK169",
        "A column's size belongs in its value object",
        "'{0}' gives the column of '{1}' {2}, which its value object '{3}' does not declare — declare {4} in '{3}' and drop the call",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A value object declared from Text or Number states its length, precision and scale once, and its "
                     + "column, its Create/TryCreate/Check and its form field all read them from there. A HasMaxLength or "
                     + "HasPrecision in Configure says it again, for one column, and leaves the rule accepting what the "
                     + "column cannot hold.",
        helpLinkUri: DiagnosticHelp.Link("RASK169"),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <summary>RASK151: One value object is stored at different sizes.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial record ContactName(string Value) : Text(Value);
    ///
    /// public sealed partial class Customer : Aggregate<CustomerId>
    /// {
    ///     public ContactName Contact { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<Customer> b) => b.Property(c => c.Contact).HasMaxLength(100);   // RASK151
    /// }
    ///
    /// public sealed partial class Supplier : Aggregate<SupplierId>
    /// {
    ///     public ContactName Contact { get; private set; }
    ///
    ///     public static void Configure(EntityTypeBuilder<Supplier> b) => b.Property(s => s.Contact).HasMaxLength(200);   // RASK151
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record CustomerContact(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial record SupplierContact(string Value) : Text(Value, MaxLength: 200);
    ///
    /// public sealed partial class Customer : Aggregate<CustomerId>
    /// {
    ///     public CustomerContact Contact { get; private set; }
    /// }
    ///
    /// public sealed partial class Supplier : Aggregate<SupplierId>
    /// {
    ///     public SupplierContact Contact { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask151 = new(
        "RASK151",
        "One value object is stored at different sizes",
        "'{0}' is stored as {1} here and as {2} elsewhere — values of different sizes are different values: declare a value object for each",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Every column of a value object takes the size it declares. Columns of one value object given "
                     + "different lengths or precisions hold different values, and each wants its own type, so its rule "
                     + "and its form field say what its column holds.",
        helpLinkUri: DiagnosticHelp.Link("RASK151"),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask169, Rask151);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start =>
        {
            var calls = new ConcurrentBag<SizeCall>();
            var held = new ConcurrentBag<IPropertySymbol>();
            var unread = new ConcurrentDictionary<INamedTypeSymbol, bool>(SymbolEqualityComparer.Default);

            start.RegisterOperationAction(c => CollectCall(c, calls, unread), OperationKind.Invocation);
            start.RegisterSymbolAction(c => CollectHolder(c, held, unread), SymbolKind.NamedType);
            start.RegisterCompilationEndAction(end => Report(end, [.. calls], [.. held], unread));
        });
    }

    // b.Property(x => x.Driver).HasMaxLength(100), the call on any builder a column is configured from.
    private static void CollectCall(OperationAnalysisContext context, ConcurrentBag<SizeCall> calls, ConcurrentDictionary<INamedTypeSymbol, bool> unread)
    {
        var call = (IInvocationOperation)context.Operation;
        if (call.TargetMethod.Name is not ("HasMaxLength" or "HasPrecision") ||
            call.Syntax is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } syntax ||
            Down(Receiver(call), "Property") is not { } property ||
            Unwrapped(Returned(Lambda(Argument(property, 0)))) is not IPropertyReferenceOperation { Instance: IParameterReferenceOperation } member ||
            Sized(member.Property.Type) is not { } valueObject)
        {
            return;
        }

        var text = ValueObjectBaseArguments.IsText(valueObject);
        if (text != string.Equals(call.TargetMethod.Name, "HasMaxLength", System.StringComparison.Ordinal))
        {
            return;
        }

        var arguments = call.Arguments.Where(a => a.Parameter?.Ordinal >= ReceiverCount(call)).Select(static a => a.Value).ToList();
        // HasPrecision(p) alone: whether EF Core keeps the scale Rask gave is not this analyzer's to guess, so the value
        // object is left alone.
        if (arguments.Count == 0 || (!text && arguments.Count == 1) ||
            arguments.Exists(static a => a.ConstantValue is not { HasValue: true, Value: int }) || HasSizeAttribute(member.Property))
        {
            unread[valueObject] = true;
            return;
        }

        var sizes = arguments.Select(static a => (int)a.ConstantValue.Value!).ToList();
        var span = TextSpan.FromBounds(access.OperatorToken.SpanStart, syntax.Span.End);
        calls.Add(new SizeCall(
            valueObject, member.Property, call.TargetMethod.Name, sizes, [.. arguments.Select(a => ConstantOf(a, valueObject, context.Compilation))],
            Location.Create(syntax.SyntaxTree, span)));
    }

    // The properties of value-object type an entity, or a value object of several values, holds: each is a column.
    private static void CollectHolder(SymbolAnalysisContext context, ConcurrentBag<IPropertySymbol> held, ConcurrentDictionary<INamedTypeSymbol, bool> unread)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (!AggregateShape.IsEntity(type) && AggregateShape.DeclaredValueBaseOf(type) is not ("Value" or "Range"))
        {
            return;
        }

        foreach (var property in type.GetMembers().OfType<IPropertySymbol>().Where(static p => !p.IsStatic && !p.IsIndexer))
        {
            if (Sized(property.Type) is not { } valueObject)
            {
                continue;
            }

            if (HasSizeAttribute(property))
            {
                unread[valueObject] = true;
            }

            held.Add(property);
        }
    }

    private static void Report(CompilationAnalysisContext context, List<SizeCall> calls, List<IPropertySymbol> held, ConcurrentDictionary<INamedTypeSymbol, bool> unread)
    {
        foreach (var group in calls.GroupBy<SizeCall, INamedTypeSymbol>(static c => c.ValueObject, SymbolEqualityComparer.Default))
        {
            var valueObject = group.Key;
            if (unread.ContainsKey(valueObject) || ValueObjectBaseArguments.Of(valueObject, context.Compilation) is not { } declared)
            {
                continue;
            }

            var named = ValueObjectBaseArguments.Named(valueObject);
            var text = ValueObjectBaseArguments.IsText(valueObject);
            var said = group.ToList();
            var configured = new HashSet<IPropertySymbol>(said.Select(static c => c.Property), SymbolEqualityComparer.Default);
            var bare = held.Where(p => SymbolEqualityComparer.Default.Equals(Sized(p.Type), valueObject) && !configured.Contains(p)).ToList();
            if (text && AggregateShape.TextKindOf(valueObject) is not null && !named.Contains(MaxLength) && bare.Count > 0)
            {
                continue; // a kind of text's own length is the generator's to know; not compared here
            }

            var sizes = said.Select(c => Describe(text, Effective(text, c.Sizes))).ToList();
            var bareSize = Describe(text, Declared(text, declared));
            var all = sizes.Concat(bare.Select(_ => bareSize)).Distinct(System.StringComparer.Ordinal).ToList();
            for (var i = 0; i < said.Count; i++)
            {
                var call = said[i];
                if (all.Count > 1)
                {
                    var others = string.Join(" and ", all.Where(s => !string.Equals(s, sizes[i], System.StringComparison.Ordinal)));
                    context.ReportDiagnostic(Diagnostic.Create(Rask151, call.Location, valueObject.Name, sizes[i], others));
                }
                else if (Moved(text, call, named, declared) is { Count: > 0 } moved)
                {
                    var properties = ImmutableDictionary.CreateBuilder<string, string?>(System.StringComparer.Ordinal);
                    properties[ValueObjectKey] = MetadataName(valueObject);
                    foreach (var (name, value, constant) in moved)
                    {
                        properties[name] = value.ToString(CultureInfo.InvariantCulture);
                        if (constant is not null && NameAt(constant, valueObject, context.Compilation) is { } written)
                        {
                            properties[name + ConstantSuffix] = written;
                        }
                    }

                    var declaration = string.Join(", ", moved.Select(static m => m.Name + ": " + m.Value.ToString(CultureInfo.InvariantCulture)));
                    context.ReportDiagnostic(Diagnostic.Create(
                        Rask169, call.Location, properties.ToImmutable(), call.Method, call.Property.Name, sizes[i], valueObject.Name, declaration));
                }
            }
        }
    }

    // What the call says that the value object does not, when the value object says nothing the call contradicts.
    private static List<(string Name, int Value, IFieldSymbol? Constant)>? Moved(
        bool text, SizeCall call, HashSet<string> named, Dictionary<string, int> declared)
    {
        if (text)
        {
            return named.Contains(MaxLength) ? null : [(MaxLength, call.Sizes[0], call.Constants[0])];
        }

        var moved = new List<(string, int, IFieldSymbol?)>();
        if (!named.Contains(Precision))
        {
            moved.Add((Precision, call.Sizes[0], call.Constants[0]));
        }
        else if (!declared.TryGetValue(Precision, out var precision) || precision != call.Sizes[0])
        {
            return null;
        }

        if (!named.Contains(Scale))
        {
            moved.Add((Scale, call.Sizes[1], call.Constants[1]));
        }
        else if (!declared.TryGetValue(Scale, out var scale) || scale != call.Sizes[1])
        {
            return null;
        }

        return moved;
    }

    // The size a call gives the column: HasMaxLength(n), or HasPrecision(p, s).
    private static (int? First, int? Second) Effective(bool text, List<int> sizes) =>
        text ? (sizes[0], null) : (sizes[0], sizes[1]);

    // The size the value object gives a column no call sizes: its MaxLength, or its precision and scale as Rask maps them.
    private static (int? First, int? Second) Declared(bool text, Dictionary<string, int> declared)
    {
        if (text)
        {
            return declared.TryGetValue(MaxLength, out var length) && length > 0 ? (length, null) : (null, null);
        }

        var scale = declared.TryGetValue(Scale, out var s) ? s : (int?)null;
        if (declared.TryGetValue(Precision, out var p))
        {
            return (p, scale ?? 0);
        }

        return scale is not null ? (DefaultPrecision, scale) : (null, null);
    }

    private static string Describe(bool text, (int? First, int? Second) size)
    {
        if (text)
        {
            return size.First is { } length ? "a length of " + length.ToString(CultureInfo.InvariantCulture) : "no length";
        }

        if (size.First is not { } precision)
        {
            return "no precision";
        }

        var scaled = size.Second is { } scale ? "," + scale.ToString(CultureInfo.InvariantCulture) : "";
        return "decimal(" + precision.ToString(CultureInfo.InvariantCulture) + scaled + ")";
    }

    // The value object declared from Text or Number a property of this type holds, nullable or not.
    private static INamedTypeSymbol? Sized(ITypeSymbol type) =>
        type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) is INamedTypeSymbol named &&
        AggregateShape.ValueBaseOf(named) is "Text" or "Number" &&
        AggregateShape.DeclaredValueBaseOf(named) is "Text" or "Number"
            ? named
            : null;

    // [MaxLength], [StringLength] or [Precision] on the property: RASK128 compares those.
    private static bool HasSizeAttribute(IPropertySymbol property) =>
        property.GetAttributes().Any(static a => a.AttributeClass?.Name is "MaxLengthAttribute" or "StringLengthAttribute" or "PrecisionAttribute");

    // The constant field a size was given as, when the value object can see it too.
    private static IFieldSymbol? ConstantOf(IOperation argument, INamedTypeSymbol valueObject, Compilation compilation) =>
        Unwrapped(argument) is IFieldReferenceOperation { Field: { IsConst: true, ContainingType: not null } field } &&
        compilation.IsSymbolAccessibleWithin(field, valueObject)
            ? field
            : null;

    // `Limits.Name` as the value object's own declaration names it, so the fix writes what the call wrote.
    private static string? NameAt(IFieldSymbol constant, INamedTypeSymbol valueObject, Compilation compilation)
    {
        if (valueObject.DeclaringSyntaxReferences.FirstOrDefault() is not { } declaration ||
            !compilation.ContainsSyntaxTree(declaration.SyntaxTree))
        {
            return null;
        }

#pragma warning disable RS1030 // the value object is declared in another file than the call; asked once per fix offered
        var model = compilation.GetSemanticModel(declaration.SyntaxTree);
#pragma warning restore RS1030
        return SymbolEqualityComparer.Default.Equals(constant.ContainingType, valueObject)
            ? constant.Name
            : constant.ContainingType.ToMinimalDisplayString(model, declaration.Span.Start) + "." + constant.Name;
    }

    // The name the compilation finds the value object by: `Package.Limits+Name` for a nested one.
    private static string MetadataName(INamedTypeSymbol type)
    {
        var nesting = new List<string> { type.MetadataName };
        for (var outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
        {
            nesting.Insert(0, outer.MetadataName);
        }

        var name = string.Join("+", nesting);
        return type.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() + "." + name : name;
    }

    // The chain step called `name` a call is made on, however many steps down.
    private static IInvocationOperation? Down(IOperation? receiver, string name)
    {
        while (receiver is IInvocationOperation step)
        {
            if (string.Equals(step.TargetMethod.Name, name, System.StringComparison.Ordinal))
            {
                return step;
            }

            receiver = Receiver(step);
        }

        return null;
    }

    private sealed record SizeCall(
        INamedTypeSymbol ValueObject, IPropertySymbol Property, string Method, List<int> Sizes, List<IFieldSymbol?> Constants, Location Location);
}
