using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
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
/// Writes the generated half of a fixed set of values declared in code — <c>public sealed partial record PackageType : Code</c>
/// with <c>public static readonly PackageType Box = new(1, "D");</c> — from its static fields of its own type, with no
/// reflection: <c>All</c>, <c>Every</c>, <c>Create</c>, <c>TryCreate</c>, <c>Check</c>, <c>Code</c>, <c>Name</c> (each
/// value's <c>[Display(Name)]</c>), <c>IsRetired</c> (<c>[Retired]</c>), <c>IsKnown</c>, equality by the stored value, and
/// the JSON converter that writes the stored value.
/// </summary>
/// <remarks>
/// The values are listed in the order they are declared, or as <c>[Display(Order = …)]</c> says (one without counted as
/// 10000, as ASP.NET's scaffolding does), so a picker offers them in that order.
/// </remarks>
[Generator]
public sealed class CodeGenerator : IIncrementalGenerator
{
    /// <summary>RASK317: A code is not declared as Rask writes one.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed record Colour : Code<string>   // RASK317
    /// {
    ///     public static readonly Colour Red = new("R");
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record Colour : Code<string>
    /// {
    ///     public static readonly Colour Red = new("R");
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask317 = new(
        "RASK317",
        "A code is not declared as Rask writes one",
        "'{0}' is a code, declared from Rask.Values.{1}, so it must be {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A record deriving from Rask.Values.Code or Code<TValue> gets All, Every, Create, Name and its equality generated "
                     + "into it, so it has to be partial; it is the set of values itself, never a base for another, so it has to "
                     + "be sealed and derive from Code or Code<TValue> directly; and its values are stored as a string, an int, a "
                     + "long, a short or a byte.",
        helpLinkUri: DiagnosticHelp.Link("RASK317"));

    /// <summary>RASK318: Two values of a code are stored as the same value.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record Colour : Code
    /// {
    ///     public static readonly Colour Red = new(1, "R");
    ///
    ///     public static readonly Colour Green = new(1, "G");   // RASK318
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record Colour : Code
    /// {
    ///     public static readonly Colour Red = new(1, "R");
    ///
    ///     public static readonly Colour Green = new(2, "G");
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask318 = new(
        "RASK318",
        "Two values of a code are stored as the same value",
        "'{0}' and '{1}' of {2} are both stored as {3} — each value of a code is stored as itself, so give each one a value of its own",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A column holds a code's stored value and a read finds the value by it, so two statics stored as the same "
                     + "value would read back as one of them.",
        helpLinkUri: DiagnosticHelp.Link("RASK318"));

    private const string DisplayAttribute = "System.ComponentModel.DataAnnotations.DisplayAttribute";
    private const string RetiredAttribute = "Rask.Values.RetiredAttribute";
    private const string JsonConverterAttribute = "System.Text.Json.Serialization.JsonConverterAttribute";
    private const int Unordered = 10000;
    private const string ReadOnlyList = "global::System.Collections.Generic.IReadOnlyList";

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var codes = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is RecordDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, token) => Describe(ctx, token))
            .Where(static code => code is not null)
            .Select(static (code, _) => code!);

        context.RegisterSourceOutput(codes.Collect(), static (spc, all) => Emit(spc, all));
    }

    private static CodeType? Describe(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        var node = (RecordDeclarationSyntax)ctx.Node;
        if (ctx.SemanticModel.GetDeclaredSymbol(node, token) is not INamedTypeSymbol { IsAbstract: false } type ||
            !IsFirstDeclaration(type, node))
        {
            return null;
        }

        var stored = AggregateShape.CodeStoredOf(type);
        if (stored is null)
        {
            return null;
        }

        var problem = ProblemOf(type, stored, out var containers);
        var isId = AggregateShape.IsIdCode(type);
        var storedName = stored.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var values = problem is null ? ValuesOf(type, token) : [];

        return new CodeType(
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            type.Name,
            type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : "",
            AggregateShape.CodeBaseOf(type) ?? "Code<" + stored.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + ">",
            new EquatableArray<string>([.. containers]),
            storedName,
            isId,
            new EquatableArray<CodeValue>([.. values]),
            DeclaresConstructor(type, stored, isId),
            DeclaresMember(type, "Code"),
            DeclaresMember(type, "Name"),
            DeclaresEquals(type),
            DeclaresJson(type),
            problem,
            SymbolLocation.From(type));
    }

    // What the declaration lacks, in the words of RASK317's message — or null when Rask can write its other half.
    private static string? ProblemOf(INamedTypeSymbol type, ITypeSymbol stored, out List<string> containers)
    {
        containers = [];
        string? problem = null;
        if (AggregateShape.CodeBaseOf(type) is null)
        {
            problem = "derived from Code or Code<TValue> directly";
        }
        else if (!AggregateShape.IsCodeStorable(stored))
        {
            problem = "stored as a string, an int, a long, a short or a byte";
        }
        else if (type.IsGenericType)
        {
            problem = "a type of its own, not a generic one";
        }
        else if (!type.IsSealed || !IsPartial(type))
        {
            problem = "'sealed partial'";
        }

        for (var outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
        {
            if (!IsPartial(outer))
            {
                problem ??= "'partial', and so must '" + outer.Name + "', which it is nested in";
            }

            containers.Insert(0, "partial " + Keyword(outer) + " " + outer.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
        }

        return problem;
    }

    // Its values: every static readonly field of its own type, in the order a picker offers them.
    private static List<CodeValue> ValuesOf(INamedTypeSymbol type, CancellationToken token)
    {
        var declared = type.GetMembers().OfType<IFieldSymbol>()
            .Where(field => field is { IsStatic: true, IsReadOnly: true, IsImplicitlyDeclared: false } &&
                            SymbolEqualityComparer.Default.Equals(field.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), type))
            .Select((field, index) => Value(field, index, token))
            .ToList();

        return [.. declared.OrderBy(static v => v.Order).ThenBy(static v => v.Index)];
    }

    private static CodeValue Value(IFieldSymbol field, int index, CancellationToken token)
    {
        string? name = null;
        var order = Unordered;
        var retired = false;
        foreach (var attribute in field.GetAttributes())
        {
            switch (attribute.AttributeClass?.ToDisplayString())
            {
                case DisplayAttribute:
                    var named = attribute.NamedArguments.ToDictionary(static a => a.Key, static a => a.Value.Value, StringComparer.Ordinal);
                    name = !named.ContainsKey("ResourceType") && named.TryGetValue("Name", out var said) && said is string text ? text : null;
                    order = named.TryGetValue("Order", out var given) && given is int number ? number : Unordered;
                    break;
                case RetiredAttribute:
                    retired = true;
                    break;
            }
        }

        return new CodeValue(Escaped(field.Name), name, retired, order, index, StoredConstant(field, token), SymbolLocation.From(field));
    }

    // The stored value its initializer hands the constructor first — `new(1, "D")` is 1 — when it is written as a literal.
    private static string? StoredConstant(IFieldSymbol field, CancellationToken token)
    {
        if (field.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(token) is not VariableDeclaratorSyntax { Initializer.Value: { } made })
        {
            return null;
        }

        var arguments = made switch
        {
            ImplicitObjectCreationExpressionSyntax implicitly => implicitly.ArgumentList,
            ObjectCreationExpressionSyntax explicitly => explicitly.ArgumentList,
            _ => null,
        };

        return arguments is { Arguments.Count: > 0 } && arguments.Arguments[0].Expression is LiteralExpressionSyntax { Token.Value: { } value }
            ? Convert.ToString(value, CultureInfo.InvariantCulture)
            : null;
    }

    // A member named as a keyword (`@class`) is written with its @.
    private static string Escaped(string name) =>
        SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(name) == SyntaxKind.None ? name : "@" + name;

    // The constructor an unknown value is made through: (int, string) for a Code, (TValue) for a Code<TValue>.
    private static bool DeclaresConstructor(INamedTypeSymbol type, ITypeSymbol stored, bool isId) =>
        type.InstanceConstructors.Any(c => !c.IsImplicitlyDeclared && (isId
            ? c.Parameters.Length == 2 && c.Parameters[0].Type.SpecialType == SpecialType.System_Int32 &&
              c.Parameters[1].Type.SpecialType == SpecialType.System_String
            : c.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(c.Parameters[0].Type, stored)));

    private static bool DeclaresMember(INamedTypeSymbol type, string name) =>
        type.GetMembers(name).Any(static m => !m.IsImplicitlyDeclared);

    private static bool DeclaresEquals(INamedTypeSymbol type) =>
        type.GetMembers("Equals").OfType<IMethodSymbol>().Any(m => !m.IsImplicitlyDeclared && m.Parameters.Length == 1 &&
                                                                  SymbolEqualityComparer.Default.Equals(
                                                                      m.Parameters[0].Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), type));

    private static bool DeclaresJson(INamedTypeSymbol type) =>
        type.GetAttributes().Any(static a => string.Equals(a.AttributeClass?.ToDisplayString(), JsonConverterAttribute, StringComparison.Ordinal));

    // One declaration speaks for a partial record: the first.
    private static bool IsFirstDeclaration(INamedTypeSymbol type, RecordDeclarationSyntax node) =>
        type.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is RecordDeclarationSyntax first &&
        first.SyntaxTree == node.SyntaxTree && first.Span == node.Span;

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

    private static void Emit(SourceProductionContext context, ImmutableArray<CodeType> all)
    {
        foreach (var code in all.Distinct().OrderBy(static c => c.FullyQualifiedName, StringComparer.Ordinal))
        {
            if (code.Problem is { } problem)
            {
                context.ReportDiagnostic(Diagnostic.Create(Rask317, code.Location?.ToLocation(), code.Name, code.Base, problem));
                continue;
            }

            if (Twice(code) is { } twice)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask318, twice.Second.Location?.ToLocation(), twice.First.Name, twice.Second.Name, code.Name, twice.Second.Stored));
                continue;
            }

            context.AddSource(
                code.FullyQualifiedName.Replace("global::", "") + ".Code.g.cs",
                SourceText.From(Render(code), Encoding.UTF8));
        }
    }

    // The first two values whose initializers name the same constant stored value.
    private static (CodeValue First, CodeValue Second)? Twice(CodeType code)
    {
        var seen = new Dictionary<string, CodeValue>(StringComparer.Ordinal);
        foreach (var value in code.Values.OrderBy(static v => v.Index))
        {
            if (value.Stored is not { } stored)
            {
                continue;
            }

            if (seen.TryGetValue(stored, out var first))
            {
                return (first, value);
            }

            seen[stored] = value;
        }

        return null;
    }

    private static string Render(CodeType code)
    {
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        s.AppendLine();
        if (code.Namespace.Length > 0)
        {
            s.Append("namespace ").Append(code.Namespace).AppendLine(";");
            s.AppendLine();
        }

        foreach (var container in code.Containers)
        {
            s.AppendLine(container);
            s.AppendLine("{");
        }

        if (!code.OwnJson)
        {
            s.Append("[global::System.Text.Json.Serialization.JsonConverter(typeof(").Append(code.Name).AppendLine(".__Json))]");
        }

        s.Append("partial record ").AppendLine(code.Name);
        s.AppendLine("{");
        AppendSet(s, code);
        AppendLists(s, code);
        AppendFactories(s, code);
        AppendEquality(s, code);
        AppendJson(s, code);
        s.AppendLine("}");
        foreach (var _ in code.Containers)
        {
            s.AppendLine("}");
        }

        return s.ToString();
    }

    // The set, read the first time it is asked, after every static of the record is made; and the constructor an
    // unknown value is made through.
    private static void AppendSet(StringBuilder s, CodeType code)
    {
        var name = code.Name;
        s.Append("    private static readonly global::Rask.Values.CodeSet<").Append(name).Append(", ").Append(code.Stored).AppendLine("> __Codes = new(");
        s.Append("        static () => [").Append(string.Join(", ", code.Values.Select(static v => v.Name))).AppendLine("],");
        s.Append("        new string?[] { ").Append(string.Join(", ", code.Values.Select(static v => CodeText.LiteralOrNull(v.Display)))).AppendLine(" },");
        s.Append("        new bool[] { ").Append(string.Join(", ", code.Values.Select(static v => v.Retired ? "true" : "false"))).AppendLine(" },");
        s.Append("        static (value, code) => new ").Append(name).AppendLine(code.IsId ? "(value, code));" : "(value));");
        s.AppendLine();

        if (!code.OwnConstructor)
        {
            s.AppendLine(code.IsId
                ? "    private " + name + "(int id, string code)\n        : base(id, code)\n    {\n    }"
                : "    private " + name + "(" + code.Stored + " value)\n        : base(value)\n    {\n    }");
            s.AppendLine();
        }
    }

    // All, Every, and what each value says of itself.
    private static void AppendLists(StringBuilder s, CodeType code)
    {
        s.AppendLine("    /// <summary>Every value not retired, in the order a picker offers them.</summary>");
        s.Append("    public static ").Append(ReadOnlyList).Append('<').Append(code.Name).AppendLine("> All => __Codes.All;");
        s.AppendLine();
        s.AppendLine("    /// <summary>Every value, the retired ones too.</summary>");
        s.Append("    public static ").Append(ReadOnlyList).Append('<').Append(code.Name).AppendLine("> Every => __Codes.Every;");
        s.AppendLine();

        if (!code.OwnCode)
        {
            s.AppendLine("    /// <summary>What it is written as.</summary>");
            s.AppendLine("    public string Code => ((global::Rask.Values.ICode)this).Code;");
            s.AppendLine();
        }

        if (!code.OwnName)
        {
            s.AppendLine("    /// <inheritdoc />");
            s.AppendLine("    public override string Name => __Codes.NameOf(this);");
            s.AppendLine();
        }

        s.AppendLine("    /// <inheritdoc />");
        s.AppendLine("    public override bool IsRetired => __Codes.IsRetired(this);");
        s.AppendLine();
        s.AppendLine("    /// <inheritdoc />");
        s.AppendLine("    public override bool IsKnown => __Codes.IsKnown(this);");
        s.AppendLine();
    }

    // Create, TryCreate and Check over the stored value.
    private static void AppendFactories(StringBuilder s, CodeType code)
    {
        var name = code.Name;
        var stored = code.Stored;
        s.AppendLine("    /// <summary>The declared value <paramref name=\"value\" /> stores, retired ones included; refused under <paramref name=\"field\" /> when there is none.</summary>");
        s.AppendLine("    /// <param name=\"value\">The stored value.</param>");
        s.AppendLine("    /// <param name=\"field\">The field it came from, as a form names it; or null.</param>");
        s.AppendLine("    /// <returns>The value.</returns>");
        s.Append("    public static ").Append(name).Append(" Create(").Append(stored).AppendLine(" value, string? field = null) => __Codes.Create(value, field);");
        s.AppendLine();
        s.AppendLine("    /// <summary>The declared value <paramref name=\"value\" /> stores, without an exception.</summary>");
        s.AppendLine("    /// <param name=\"value\">The stored value.</param>");
        s.AppendLine("    /// <param name=\"code\">The value, when one is declared.</param>");
        s.AppendLine("    /// <param name=\"problems\">Why it is refused; none when it is not.</param>");
        s.AppendLine("    /// <returns>Whether one is declared.</returns>");
        s.Append("    public static bool TryCreate(").Append(stored).Append(" value, [global::System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ")
            .Append(name).Append("? code, out ").Append(ReadOnlyList).AppendLine("<global::Rask.Values.Problem> problems) =>");
        s.AppendLine("        __Codes.TryCreate(value, out code, out problems);");
        s.AppendLine();
        s.AppendLine("    /// <summary>What a field holding <paramref name=\"value\" /> is told: nothing for a declared value.</summary>");
        s.AppendLine("    /// <param name=\"value\">The stored value.</param>");
        s.AppendLine("    /// <returns>The messages.</returns>");
        s.Append("    public static global::System.Collections.Generic.IEnumerable<string> Check(").Append(stored).AppendLine(" value) => __Codes.Check(value);");
    }

    // Equal by the stored value, unless the record says otherwise.
    private static void AppendEquality(StringBuilder s, CodeType code)
    {
        if (code.OwnEquals)
        {
            return;
        }

        s.AppendLine();
        s.AppendLine("    /// <summary>Whether <paramref name=\"other\" /> stores the same value.</summary>");
        s.AppendLine("    /// <param name=\"other\">The other value.</param>");
        s.AppendLine("    /// <returns>True for the same stored value.</returns>");
        s.Append("    public bool Equals(").Append(code.Name).Append("? other) => other is not null && global::System.Collections.Generic.EqualityComparer<")
            .Append(code.Stored).AppendLine(">.Default.Equals(Value, other.Value);");
        s.AppendLine();
        s.AppendLine("    /// <inheritdoc />");
        s.Append("    public override int GetHashCode() => global::System.Collections.Generic.EqualityComparer<").Append(code.Stored)
            .AppendLine(">.Default.GetHashCode(Value);");
    }

    // The System.Text.Json converter, writing the stored value.
    private static void AppendJson(StringBuilder s, CodeType code)
    {
        if (code.OwnJson)
        {
            return;
        }

        s.AppendLine();
        s.Append("    /// <summary>Writes and reads a <see cref=\"").Append(code.Name).AppendLine("\" /> as the value it stores, for System.Text.Json.</summary>");
        s.Append("    internal sealed class __Json : global::Rask.Values.CodeJsonConverter<").Append(code.Name).Append(", ").Append(code.Stored).AppendLine(">");
        s.AppendLine("    {");
        s.AppendLine("        /// <summary>Reads through the record's values.</summary>");
        s.AppendLine("        public __Json()");
        s.AppendLine("            : base(__Codes)");
        s.AppendLine("        {");
        s.AppendLine("        }");
        s.AppendLine("    }");
    }

    /// <summary>One static of a code: its name, its words, whether it is retired, and where a picker offers it.</summary>
    private sealed record CodeValue(string Name, string? Display, bool Retired, int Order, int Index, string? Stored, SymbolLocation? Location);

    private sealed record CodeType(
        string FullyQualifiedName,
        string Name,
        string Namespace,
        string Base,
        EquatableArray<string> Containers,
        string Stored,
        bool IsId,
        EquatableArray<CodeValue> Values,
        bool OwnConstructor,
        bool OwnCode,
        bool OwnName,
        bool OwnEquals,
        bool OwnJson,
        string? Problem,
        SymbolLocation? Location);
}
