using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Generators.Globalization;

/// <summary>
///     Carries the CLDR data of every language an assembly names in code — <c>AddRask(culture: Culture.Hu)</c>,
///     <c>c.Cultures.Add(Culture.EnGB)</c> — into that assembly: its country and currency names, lists and relative times,
///     embedded as UTF-8 literals and registered with <c>Rask.Core.Globalization.CldrData</c> as the assembly loads.
/// </summary>
/// <remarks>
///     <para>
///         A <c>Culture.X</c> member access is found by its syntax first (<c>Culture.Hu</c>, <c>Values.Culture.Hu</c>), then
///         confirmed as a static member of <c>Rask.Values.Culture</c>; its language is read off the member's name
///         (<see cref="CultureMembers.LanguageOf" />: <c>EnGB</c> is English). The files are the <c>build/cldr/*.json</c>
///         <c>Rask.Core.targets</c> hands the compiler as <c>AdditionalFiles</c>, read only for the languages named.
///     </para>
///     <para>
///         A language <c>Rask.Core.targets</c> already embeds as a resource — <c>&lt;RaskCldrLanguages&gt;</c>, or the
///         languages of <c>Rask:Cultures</c> it reads out of the app's settings, which it passes on as the
///         <c>RaskCldrLanguages</c> build property — is left to it, so nothing is carried twice. A library carries what it
///         names itself. An app (an executable) that names no culture anywhere carries English, the language Rask writes
///         in when an app names none.
///     </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class CldrEmbedGenerator : IIncrementalGenerator
{
    private const string Registry = "Rask.Core.Globalization.CldrData";
    private const string Unconfigured = "en";

    private static readonly char[] ListSeparators = [';', ','];

    private static readonly char[] TagSeparators = ['-', '_'];

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var named = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is MemberAccessExpressionSyntax { Name: IdentifierNameSyntax, Expression: var on } && NamesCulture(on),
                static (ctx, ct) => LanguageNamed(ctx, ct))
            .Where(static language => language is not null)
            .Collect()
            .Select(static (languages, _) => new EquatableArray<string>(languages.Select(static l => l!).Distinct(StringComparer.Ordinal).OrderBy(static l => l, StringComparer.Ordinal)));

        var embedded = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            options.GlobalOptions.TryGetValue("build_property.RaskCldrLanguages", out var listed)
                ? new EquatableArray<string>(LanguagesOf(listed))
                : default);

        var app = context.CompilationProvider.Select(static (compilation, _) =>
            (Rask: compilation.GetTypeByMetadataName(Registry) is not null,
                Executable: compilation.Options.OutputKind is not OutputKind.DynamicallyLinkedLibrary and not OutputKind.NetModule));

        var files = context.AdditionalTextsProvider
            .Where(static file => CldrFiles.Is(file.Path))
            .Collect();

        context.RegisterSourceOutput(named.Combine(embedded).Combine(app).Combine(files), static (spc, input) =>
        {
            var (((languages, already), (rask, executable)), cldr) = input;
            if (!rask)
            {
                return;
            }

            var skipped = new HashSet<string>(already, StringComparer.Ordinal);
            IEnumerable<string> wanted = languages.Count == 0 && skipped.Count == 0 && executable ? new[] { Unconfigured } : languages;
            foreach (var language in wanted.Where(language => !skipped.Contains(language)))
            {
                Emit(spc, language, cldr, spc.CancellationToken);
            }
        });
    }

    // Cheap, syntax-only: `Culture.X`, `Values.Culture.X`, `global::Rask.Values.Culture.X`.
    private static bool NamesCulture(ExpressionSyntax on) => on switch
    {
        IdentifierNameSyntax { Identifier.ValueText: "Culture" } => true,
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Culture" } => true,
        AliasQualifiedNameSyntax { Name.Identifier.ValueText: "Culture" } => true,
        _ => false,
    };

    // The language a `Culture.X` names, once the symbol says it is Rask's culture: null for any other `Culture`.
    private static string? LanguageNamed(GeneratorSyntaxContext ctx, CancellationToken ct) =>
        ctx.SemanticModel.GetSymbolInfo(ctx.Node, ct).Symbol is IPropertySymbol
        {
            IsStatic: true,
            ContainingType: { } type,
        } member && string.Equals(type.ToDisplayString(), CultureMembers.TypeName, StringComparison.Ordinal)
            ? CultureMembers.LanguageOf(member.Name)
            : null;

    // `en;hu-HU`, as Rask.Core.targets passes RaskCldrLanguages on: each entry's language, lower case.
    private static IEnumerable<string> LanguagesOf(string listed) =>
        listed.Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries)
            .Select(static entry => entry.Trim())
            .Where(static entry => entry.Length > 0)
            .Select(static entry => entry.Split(TagSeparators)[0].ToLowerInvariant())
            .Distinct(StringComparer.Ordinal);

    private static void Emit(SourceProductionContext spc, string language, ImmutableArray<AdditionalText> cldr, CancellationToken ct)
    {
        string? money = null;
        string? text = null;
        foreach (var file in cldr)
        {
            if (CldrFiles.Describe(file.Path) is { } described && string.Equals(described.Language, language, StringComparison.Ordinal))
            {
                var read = file.GetText(ct)?.ToString();
                if (described.Text)
                {
                    text ??= read;
                }
                else
                {
                    money ??= read;
                }
            }
        }

        // A language CLDR covers too little to write a file for: the app's start names it, as for any language with no data.
        if (money is null || text is null)
        {
            return;
        }

        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine();
        source.Append("file static class __RaskCldr_").AppendLine(language);
        source.AppendLine("{");
        source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        source.AppendLine("    internal static void Register() =>");
        source.Append("        global::").Append(Registry).Append(".Register(").Append(CodeText.Literal(language))
            .AppendLine(", static () => Money, static () => Text);");
        source.AppendLine();
        source.Append("    private static global::System.ReadOnlySpan<byte> Money => ").Append(CodeText.Literal(money)).AppendLine("u8;");
        source.AppendLine();
        source.Append("    private static global::System.ReadOnlySpan<byte> Text => ").Append(CodeText.Literal(text)).AppendLine("u8;");
        source.AppendLine("}");
        spc.AddSource($"RaskCldr.{language}.g.cs", SourceText.From(source.ToString(), Encoding.UTF8));
    }
}
