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
/// Writes the generated half of a secret value object — <c>public sealed partial record TaApiKey : Secret;</c> or
/// <c>public sealed partial record EszafAccessKey : SecretHash;</c>: the constructor that hands the text to its base,
/// <c>Create</c>, <c>TryCreate</c>, <c>CreateOptional</c>, <c>Check</c>, the password field a form draws for it, what
/// Rask.Data stores and loads it through (<c>IStoredSecret</c>), the mask in the debugger and in System.Text.Json; and for
/// a <c>SecretHash</c>, <c>Of(presented)</c> to find a row by, and <c>New()</c> to hand a key out.
/// </summary>
/// <remarks>
/// A secret is declared with no parameter list: a positional <c>Value</c> would be a public property, and what a secret
/// holds is read only through <c>Reveal()</c>. RASK129 refuses one that has a list, or is not <c>sealed partial</c>.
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
            AggregateShape.SecretKindOf(type) is not { } kind ||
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
            kind,
            new EquatableArray<string>([.. containers]),
            !type.GetMembers("Purpose").IsEmpty,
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
        var positional = type.DeclaringSyntaxReferences.Select(static r => r.GetSyntax())
            .OfType<RecordDeclarationSyntax>().Any(static d => d.ParameterList is not null);
        var isPartial = IsPartial(type);
        var missing = (type.IsSealed, isPartial) switch
        {
            (true, true) => null,
            (true, false) => "partial",
            (false, true) => "sealed",
            _ => "sealed partial",
        };

        if (positional)
        {
            return (missing ?? "sealed partial") + ", with no parameter list — what it holds is read only through Reveal()";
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
                    ValueObjectFactoryGenerator.Rask129, value.Location?.ToLocation(), value.Name, value.Kind, "'" + problem + "'"));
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
        var hash = string.Equals(value.Kind, "SecretHash", System.StringComparison.Ordinal);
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

        s.AppendLine("[global::System.Diagnostics.DebuggerDisplay(\"••••\")]");
        s.Append("[global::System.Text.Json.Serialization.JsonConverter(typeof(global::Rask.Values.SecretJson<").Append(name).AppendLine(">))]");
        s.Append("partial record ").Append(name).Append(" : global::Rask.Values.IStoredSecret<").Append(name).AppendLine(">");
        s.AppendLine("{");
        s.Append("    private ").Append(name).AppendLine("(string text)");
        s.AppendLine("        : base(text)");
        s.AppendLine("    {");
        s.AppendLine("    }");
        s.AppendLine();
        var what = hash ? "key" : "secret";
        AppendMaking(s, name, what);
        AppendChecks(s, name, what);
        AppendField(s, value);
        AppendStore(s, value);
        if (hash)
        {
            AppendLookup(s, name);
        }

        s.AppendLine("}");
        foreach (var _ in value.Containers)
        {
            s.AppendLine("}");
        }

        return s.ToString();
    }

    private static void AppendMaking(StringBuilder s, string name, string what)
    {
        s.Append("    /// <summary>A <see cref=\"").Append(name).Append("\" /> of <paramref name=\"text\" />, once its rules accept it.</summary>");
        s.AppendLine();
        s.Append("    /// <param name=\"text\">The ").Append(what).AppendLine(" as typed or received.</param>");
        s.AppendLine("    /// <param name=\"field\">The field it came from, as a form names it: a refusal is shown under it.</param>");
        s.AppendLine("    /// <returns>The value, its rules met.</returns>");
        s.AppendLine("    /// <exception cref=\"global::Rask.Cqrs.RaskValidationException\">A rule refuses it.</exception>");
        s.Append("    public static ").Append(name).AppendLine(" Create(string text, string? field = null) =>");
        s.Append("        TryCreate(text, out var __made, out var __problems) ? __made : throw ").Append(Rules).AppendLine(".Refused(__problems, field);");
        s.AppendLine();
        s.Append("    /// <summary>A <see cref=\"").Append(name).AppendLine("\" />, or what its rules say against it — never an exception for a refusal.</summary>");
        s.Append("    /// <param name=\"text\">The ").Append(what).AppendLine(" as typed or received.</param>");
        s.AppendLine("    /// <param name=\"result\">The value when its rules accept it; otherwise null.</param>");
        s.AppendLine("    /// <param name=\"problems\">What its rules say against it; empty when they accept it.</param>");
        s.AppendLine("    /// <returns>Whether its rules accept it.</returns>");
        s.Append("    public static bool TryCreate(string text, [global::System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ").Append(name)
            .Append("? result, out ").Append(ProblemList).AppendLine(" problems)");
        s.AppendLine("    {");
        s.Append("        using var __attempt = ").Append(Rules).AppendLine(".Attempt();");
        s.Append("        var __made = new ").Append(name).AppendLine("(text);");
        s.AppendLine("        problems = __attempt.Problems;");
        s.AppendLine("        result = problems.Count == 0 ? __made : null;");
        s.AppendLine("        return result is not null;");
        s.AppendLine("    }");
    }

    // CreateOptional and the rules' messages, as a form and a field's rule ask them.
    private static void AppendChecks(StringBuilder s, string name, string what)
    {
        s.AppendLine();
        s.AppendLine("    /// <summary>Nothing for a text left blank; otherwise <see cref=\"Create\" />.</summary>");
        s.Append("    /// <param name=\"text\">The ").Append(what).AppendLine(" as typed or received, or nothing.</param>");
        s.AppendLine("    /// <param name=\"field\">The field it came from, as a form names it: a refusal is shown under it.</param>");
        s.AppendLine("    /// <returns>The value, or null when nothing was given.</returns>");
        s.AppendLine("    /// <exception cref=\"global::Rask.Cqrs.RaskValidationException\">A rule refuses it.</exception>");
        s.Append("    public static ").Append(name).AppendLine("? CreateOptional(string? text, string? field = null) =>");
        s.AppendLine("        string.IsNullOrWhiteSpace(text) ? null : Create(text, field);");
        s.AppendLine();
        s.AppendLine("    /// <summary>What the rules say against <paramref name=\"value\" />: what a form and a generated write ask.</summary>");
        s.AppendLine("    /// <param name=\"value\">The text as a form holds it; null when it is empty.</param>");
        s.AppendLine("    /// <returns>The messages its rules give; empty when they accept it.</returns>");
        s.AppendLine(Hidden);
        s.AppendLine("    public static global::System.Collections.Generic.IReadOnlyList<string> __Problems(string? value)");
        s.AppendLine("    {");
        s.AppendLine("        TryCreate(value ?? \"\", out _, out var __problems);");
        s.Append("        return ").Append(Rules).AppendLine(".Messages(__problems);");
        s.AppendLine("    }");
        s.AppendLine();
        s.Append("    /// <summary>What the rules of <see cref=\"").Append(name)
            .AppendLine("\" /> say against <paramref name=\"value\" />, as a field's rule: <c>.Validate(X.Check)</c>.</summary>");
        s.AppendLine("    /// <param name=\"value\">The text as the field holds it.</param>");
        s.AppendLine("    /// <returns>The messages its rules give, the same its <c>Create</c> refuses with; empty when they accept it.</returns>");
        s.AppendLine("    public static global::System.Collections.Generic.IEnumerable<string> Check(string? value) => __Problems(value);");
    }

    // A password input that the server never writes a value into, and the browser offers nothing for.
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

    private static void AppendStore(StringBuilder s, SecretValue value)
    {
        var name = value.Name;
        if (!value.OwnPurpose)
        {
            s.AppendLine();
            s.Append("    static string global::Rask.Values.IStoredSecret<").Append(name).Append(">.Purpose => \"").Append(name).AppendLine("\";");
        }

        s.AppendLine();
        s.Append("    static ").Append(name).Append(" global::Rask.Values.IStoredSecret<").Append(name).AppendLine(">.FromStore(string stored)");
        s.AppendLine("    {");
        s.Append("        using var __loading = ").Append(Rules).AppendLine(".Loading();");
        s.Append("        return new ").Append(name).AppendLine("(stored);");
        s.AppendLine("    }");
    }

    private static void AppendLookup(StringBuilder s, string name)
    {
        s.AppendLine();
        s.AppendLine("    /// <summary>");
        s.AppendLine("    ///     The stored form of <paramref name=\"presented\" />, to find its row by — <c>Where(k =&gt; k.Key == X.Of(presented))</c> —");
        s.AppendLine("    ///     whatever its rules say: a key they refuse finds no row.");
        s.AppendLine("    /// </summary>");
        s.AppendLine("    /// <param name=\"presented\">The key as it came back: a header, a link, a form.</param>");
        s.AppendLine("    /// <returns>Its hash, equal to the stored one of the same key.</returns>");
        s.Append("    public static ").Append(name).AppendLine(" Of(string? presented)");
        s.AppendLine("    {");
        s.Append("        using var __attempt = ").Append(Rules).AppendLine(".Attempt();");
        s.Append("        return new ").Append(name).AppendLine("(presented ?? \"\");");
        s.AppendLine("    }");
        s.AppendLine();
        s.AppendLine("    /// <summary>");
        s.AppendLine("    ///     A new key to hand out once — 256 random bits as URL-safe text after <paramref name=\"prefix\" /> — and the value");
        s.AppendLine("    ///     to store in its place: <c>var (key, stored) = X.New(\"ta_\");</c>");
        s.AppendLine("    /// </summary>");
        s.AppendLine("    /// <param name=\"prefix\">What the key starts with, to tell it apart where it is pasted; none by default.</param>");
        s.AppendLine("    /// <returns>The key, and its hash.</returns>");
        s.AppendLine("    /// <exception cref=\"global::Rask.Cqrs.RaskValidationException\">The record's own rules refuse the key made.</exception>");
        s.Append("    public static (string Key, ").Append(name).AppendLine(" Stored) New(string prefix = \"\")");
        s.AppendLine("    {");
        s.AppendLine("        var key = prefix + global::System.Buffers.Text.Base64Url.EncodeToString(global::System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));");
        s.AppendLine("        return (key, Create(key));");
        s.AppendLine("    }");
    }

    /// <summary>A secret value object, as its generated half is written.</summary>
    private sealed record SecretValue(
        string FullyQualifiedName,
        string Name,
        string Namespace,
        string Kind,
        EquatableArray<string> Containers,
        bool OwnPurpose,
        bool HasFieldSeam,
        string? Problem,
        SymbolLocation? Location);
}
