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
/// Writes the generated half of a secret — <c>public sealed partial record CarrierApiKey(string Value) : Secret;</c>:
/// <c>Create</c>, <c>TryCreate</c>, <c>CreateOptional</c> and <c>Check</c> (an empty value refused, the value trimmed), the
/// password input a form draws for it (<c>__Field</c>), and the mask the debugger shows.
/// </summary>
/// <remarks>
/// RASK129 refuses one that is not <c>sealed partial</c>, or that does not hold its one text as <c>(string Value)</c>.
/// </remarks>
[Generator]
public sealed class SecretValueGenerator : IIncrementalGenerator
{
    private const string Rules = "global::Rask.Values.GeneratedValueRules";
    private const string ProblemList = "global::System.Collections.Generic.IReadOnlyList<global::Rask.Values.Problem>";
    private const string Hidden = "    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]";

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var secrets = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is RecordDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, token) => Describe(ctx, token))
            .Where(static value => value is not null)
            .Select(static (value, _) => value!);

        context.RegisterSourceOutput(secrets.Collect(), static (spc, all) => Emit(spc, all));
    }

    private static SecretValue? Describe(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        var node = (RecordDeclarationSyntax)ctx.Node;
        if (ctx.SemanticModel.GetDeclaredSymbol(node, token) is not INamedTypeSymbol type ||
            !AggregateShape.IsSecretKind(type) ||
            !IsFirstDeclaration(type, node))
        {
            return null;
        }

        var containers = new List<string>();
        var problem = Lacks(type);
        for (var outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
        {
            if (!IsPartial(outer))
            {
                problem ??= "partial, and so must '" + outer.Name + "', which it is nested in";
            }

            containers.Insert(0, "partial " + Keyword(outer) + " " + outer.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
        }

        return new SecretValue(
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            type.Name,
            type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : "",
            new EquatableArray<string>([.. containers]),
            ctx.SemanticModel.Compilation.GetTypeByMetadataName("Rask.Core.Forms.FieldShape") is not null,
            problem,
            SymbolLocation.From(type));
    }

    // One declaration speaks for a partial record: the first.
    private static bool IsFirstDeclaration(INamedTypeSymbol type, RecordDeclarationSyntax node) =>
        type.DeclaringSyntaxReferences.Select(static r => r.GetSyntax()).OfType<RecordDeclarationSyntax>().FirstOrDefault() is { } first &&
        first.SyntaxTree == node.SyntaxTree && first.Span == node.Span;

    // What the declaration lacks, in the words of RASK129's message.
    private static string? Lacks(INamedTypeSymbol type)
    {
        var missing = (type.IsSealed, IsPartial(type)) switch
        {
            (true, true) => null,
            (true, false) => "partial",
            (false, true) => "sealed",
            _ => "sealed partial",
        };

        var holdsText = type.InstanceConstructors.Any(static c =>
            c.Parameters.Length == 1 && c.Parameters[0] is { Name: "Value", Type.SpecialType: SpecialType.System_String });
        if (!holdsText)
        {
            return (missing ?? "sealed partial") + ", holding its one text as (string Value)";
        }

        return type.IsGenericType ? "a type of its own, not generic" : missing;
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

    private static void Emit(SourceProductionContext context, ImmutableArray<SecretValue> all)
    {
        foreach (var value in all.Distinct().OrderBy(static v => v.FullyQualifiedName, System.StringComparer.Ordinal))
        {
            if (value.Problem is { } problem)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    ValueObjectFactoryGenerator.Rask129, value.Location?.ToLocation(), value.Name, "Secret", "'" + problem + "'"));
                continue;
            }

            context.AddSource(
                value.FullyQualifiedName.Replace("global::", "") + ".Secret.g.cs",
                SourceText.From(Render(value), Encoding.UTF8));
        }
    }

    private static string Render(SecretValue value)
    {
        var name = value.Name;
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        s.AppendLine();
        if (value.Namespace.Length > 0)
        {
            s.Append("namespace ").Append(value.Namespace).AppendLine(";");
            s.AppendLine();
        }

        foreach (var container in value.Containers)
        {
            s.AppendLine(container);
            s.AppendLine("{");
        }

        s.Append("[global::System.Text.Json.Serialization.JsonConverter(typeof(global::Rask.Values.SecretJson<").Append(name).AppendLine(">))]");
        s.Append("partial record ").AppendLine(name);
        s.AppendLine("{");
        AppendMaking(s, name);
        AppendChecks(s, name);
        AppendField(s, value);
        s.AppendLine("}");
        foreach (var _ in value.Containers)
        {
            s.AppendLine("}");
        }

        return s.ToString();
    }

    private static void AppendMaking(StringBuilder s, string name)
    {
        s.Append("    /// <summary>A <see cref=\"").Append(name).AppendLine("\" /> of <paramref name=\"value\" />, trimmed; an empty one is refused.</summary>");
        s.AppendLine("    /// <param name=\"value\">The secret as typed or received.</param>");
        s.AppendLine("    /// <param name=\"field\">The field it came from, as a form names it: a refusal is shown under it.</param>");
        s.AppendLine("    /// <returns>The secret.</returns>");
        s.AppendLine("    /// <exception cref=\"global::Rask.UnprocessableContent\">The value is empty.</exception>");
        s.Append("    public static ").Append(name).AppendLine(" Create(string? value, string? field = null) =>");
        s.Append("        TryCreate(value, out var __made, out var __problems) ? __made : throw ").Append(Rules).AppendLine(".Refused(__problems, field);");
        s.AppendLine();
        s.Append("    /// <summary>A <see cref=\"").Append(name).AppendLine("\" />, or what its rules say against it — never an exception for a refusal.</summary>");
        s.AppendLine("    /// <param name=\"value\">The secret as typed or received.</param>");
        s.AppendLine("    /// <param name=\"result\">The secret when the value is filled; otherwise null.</param>");
        s.AppendLine("    /// <param name=\"problems\">What its rules say against it; empty when they accept it.</param>");
        s.AppendLine("    /// <returns>Whether its rules accept it.</returns>");
        s.Append("    public static bool TryCreate(string? value, [global::System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ").Append(name)
            .Append("? result, out ").Append(ProblemList).AppendLine(" problems)");
        s.AppendLine("    {");
        s.Append("        problems = ").Append(Rules).AppendLine(".Unfilled(value);");
        s.Append("        result = problems.Count == 0 ? new ").Append(name).AppendLine("(value!.Trim()) : null;");
        s.AppendLine("        return result is not null;");
        s.AppendLine("    }");
    }

    // CreateOptional and the rules' messages, as a form and a field's rule ask them.
    private static void AppendChecks(StringBuilder s, string name)
    {
        s.AppendLine();
        s.AppendLine("    /// <summary>Nothing for a value left blank; otherwise <see cref=\"Create\" />.</summary>");
        s.AppendLine("    /// <param name=\"value\">The secret as typed or received, or nothing.</param>");
        s.AppendLine("    /// <param name=\"field\">The field it came from, as a form names it.</param>");
        s.AppendLine("    /// <returns>The secret, or null when nothing was given.</returns>");
        s.Append("    public static ").Append(name).AppendLine("? CreateOptional(string? value, string? field = null) =>");
        s.AppendLine("        string.IsNullOrWhiteSpace(value) ? null : Create(value, field);");
        s.AppendLine();
        s.AppendLine("    /// <summary>What the rules say against <paramref name=\"value\" />: what a form and a generated write ask.</summary>");
        s.AppendLine("    /// <param name=\"value\">The text as a form holds it; null when it is empty.</param>");
        s.AppendLine("    /// <returns>The messages its rules give; empty when they accept it.</returns>");
        s.AppendLine(Hidden);
        s.AppendLine("    public static global::System.Collections.Generic.IReadOnlyList<string> __Problems(string? value) =>");
        s.Append("        ").Append(Rules).Append(".Messages(").Append(Rules).AppendLine(".Unfilled(value));");
        s.AppendLine();
        s.Append("    /// <summary>What the rules of <see cref=\"").Append(name)
            .AppendLine("\" /> say against <paramref name=\"value\" />, as a field's rule: <c>.Validate(X.Check)</c>.</summary>");
        s.AppendLine("    /// <param name=\"value\">The text as the field holds it.</param>");
        s.AppendLine("    /// <returns>The messages its rules give; empty when they accept it.</returns>");
        s.AppendLine("    public static global::System.Collections.Generic.IEnumerable<string> Check(string? value) => __Problems(value);");
    }

    // A password input the server never writes a stored value into, and the browser offers nothing for.
    private static void AppendField(StringBuilder s, SecretValue value)
    {
        if (!value.HasFieldSeam)
        {
            return;
        }

        s.AppendLine();
        s.AppendLine("    /// <summary>What a control bound to it is told: a password input, never filled in.</summary>");
        s.AppendLine(Hidden);
        s.AppendLine("    public static global::Rask.Core.Forms.FieldShape __Field { get; } =");
        s.AppendLine("        new(global::Rask.Core.Forms.FieldKind.Text) { Input = global::Rask.Core.InputType.Password, AutoComplete = \"off\" };");
    }

    /// <summary>A secret value object, as its generated half is written.</summary>
    private sealed record SecretValue(
        string FullyQualifiedName,
        string Name,
        string Namespace,
        EquatableArray<string> Containers,
        bool HasFieldSeam,
        string? Problem,
        SymbolLocation? Location);
}
