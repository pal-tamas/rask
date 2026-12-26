using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
/// Gives each <c>DbContext</c> a server app declares an <c>IDesignTimeDbContextFactory&lt;T&gt;</c>, so
/// <c>dotnet ef migrations add</c> builds it from configuration — <c>Rask:Database:Provider</c> and
/// <c>Rask:ConnectionStrings:App</c> — instead of starting the app.
/// </summary>
/// <remarks>
/// <para>
/// Without one, <c>dotnet ef</c> runs Program.cs up to <c>Build()</c> to find the context in the container, so a
/// host that cannot start on a developer's machine — a vault it reads, a database it migrates, a check it makes —
/// cannot have migrations made for it either. EF finds a factory by reflection in the context's assembly and the
/// startup assembly, and once it has one it runs nothing else.
/// </para>
/// <para>
/// Not for <c>RaskAppDbContext</c>, a <c>RaskApp</c>'s own context: its model follows the batteries Program.cs
/// switches on and off, which only running Program.cs can tell, so <c>dotnet ef</c> keeps building it from the host.
/// And nothing for a context the app wrote a factory for, or EF would find two.
/// </para>
/// <para>
/// The app's wall-clock zone is read from the code, since Program.cs does not run: the string constant its
/// <c>AddRask(timeZone: …)</c> or a RaskApp's <c>c.TimeZone = …</c> names, which the factory hands to <c>AddRask</c>
/// as the host would — so a migration that rewrites moments to UTC fixes in the app's zone, never the zone of the
/// machine that adds it. A zone that is no constant, or two different ones, are not guessed between: the factory
/// names none, and such a migration is refused with the way to name it.
/// </para>
/// <para>
/// How the app keeps its moments is read the same way — <c>AddRask(storedTimes: StoredTimes.Local)</c> or
/// <c>c.StoredTimes = StoredTimes.Local</c> — so a migration of an app that keeps the wall clock never rewrites it to
/// UTC. One the code chooses with an expression only the running app can evaluate stops the tool instead. Where the code
/// names neither, the factory reads <c>Rask:TimeZone</c> and <c>Rask:StoredTimes</c> from the configuration it built,
/// as a RaskApp does — a new app's scaffold sets both in appsettings.json.
/// </para>
/// <para>
/// The app's language is read the same way — <c>AddRask(culture: Culture.Hu)</c> or a RaskApp's first <c>c.Cultures.Add(Culture.Hu)</c>
/// — and handed to <c>AddRask</c>, so the model's text columns are annotated with the language the app's database compares
/// in. Where the code names none, <c>AddRask</c> reads <c>Rask:Cultures</c> from the configuration, as the app does.
/// </para>
/// <para>
/// Configuration is where an app says all three (<c>"Rask": { "Cultures": [ "hu" ], "TimeZone": …, "StoredTimes": … }</c>),
/// and what the code names is an override. The constants it reads are also written into the app's assembly as
/// <c>AssemblyMetadata</c> (<c>Rask:TimeZone</c>, <c>Rask:StoredTimes</c>, <c>Rask:Culture</c>; <see cref="AppMetadataEmitter" />),
/// with a context or none, so the app's tests — which do not run Program.cs either — keep moments and order text as the
/// app does.
/// </para>
/// </remarks>
[Generator]
public sealed class DesignTimeFactoryGenerator : IIncrementalGenerator
{
    private const string DbContextName = "Microsoft.EntityFrameworkCore.DbContext";
    private const string DbContextOptionsName = "Microsoft.EntityFrameworkCore.DbContextOptions";
    private const string FactoryInterfaceName = "Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory`1";
    private const string RaskAppDbContextName = "Rask.RaskAppDbContext";
    private const string UseRaskDatabaseHost = "Rask.RaskDatabaseDbContextOptionsExtensions";
    private const string AddRaskDataHost = "Rask.Server.RaskDataHostExtensions";
    private const string WebApplicationName = "Microsoft.AspNetCore.Builder.WebApplication";
    private const string AddRaskHost = "Rask.Server.RaskEndpointExtensions";

    // builder.AddRask(…), which takes the same arguments.
    private const string AddRaskBuilderHost = "Rask.Server.RaskHostBuilderExtensions";
    private const string RaskAppOptionsName = "Rask.RaskAppOptions";

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Only where the generated code compiles and means something: an app on Rask.Server, which owns
        // UseRaskDatabase and WebApplication — and never Rask.Server itself, whose own context is RaskAppDbContext.
        var enabled = context.CompilationProvider.Select(static (compilation, _) =>
            !string.Equals(compilation.AssemblyName, "Rask.Server", StringComparison.Ordinal)
            && compilation.GetTypeByMetadataName(UseRaskDatabaseHost) is not null
            && compilation.GetTypeByMetadataName(WebApplicationName) is not null
            && compilation.GetTypeByMetadataName(FactoryInterfaceName) is not null);

        var classes = Facts(
            context, static (node, _) => node is ClassDeclarationSyntax { BaseList.Types.Count: > 0 }, static (ctx, _) => Classify(ctx));
        var handWired = Facts(
            context,
            static (node, _) => node is InvocationExpressionSyntax invocation && IsAddRaskDataCall(invocation),
            static (ctx, _) => HandWiredContext(ctx));

        var zones = Facts(context, static (node, _) => NamesAZone(node), static (ctx, _) => ZoneNamed(ctx));
        var stored = Facts(context, static (node, _) => ChoosesStoredTimes(node), static (ctx, _) => StoredTimesChosen(ctx));
        var cultures = Facts(context, static (node, _) => NamesACulture(node), static (ctx, _) => CultureNamed(ctx));

        RegisterAppMetadata(context, zones, stored, cultures);

        context.RegisterSourceOutput(
            classes.Combine(handWired).Combine(zones).Combine(stored).Combine(cultures).Combine(enabled),
            static (spc, input) =>
            {
                if (input.Right)
                {
                    var (((((found, wired), zones), stored), cultures), _) = input;
                    Emit(spc, found, wired, new DesignTimeClock(AppZone(zones), AppStoredTimes(stored)), AppCulture(cultures));
                }
            });
    }

    // Every fact of one kind the app's code states, where the node names one.
    private static IncrementalValueProvider<ImmutableArray<T>> Facts<T>(
        IncrementalGeneratorInitializationContext context,
        Func<SyntaxNode, System.Threading.CancellationToken, bool> names,
        Func<GeneratorSyntaxContext, System.Threading.CancellationToken, T?> fact)
        where T : class =>
        context.SyntaxProvider
            .CreateSyntaxProvider(names, fact)
            .Where(static f => f is not null)
            .Select(static (f, _) => f!)
            .Collect();

    // The same clock and language, written into any assembly that wires a Rask server host — with a database or none — for
    // the app's tests to adopt: they start no host, and a TestDatabase keeps moments and compares text as the app's does.
    private static void RegisterAppMetadata(
        IncrementalGeneratorInitializationContext context,
        IncrementalValueProvider<ImmutableArray<ZoneFact>> zones,
        IncrementalValueProvider<ImmutableArray<StoredTimesFact>> stored,
        IncrementalValueProvider<ImmutableArray<CultureFact>> cultures)
    {
        var hosted = context.CompilationProvider.Select(static (compilation, _) =>
            !string.Equals(compilation.AssemblyName, "Rask.Server", StringComparison.Ordinal)
            && compilation.GetTypeByMetadataName(AddRaskHost) is not null);

        context.RegisterSourceOutput(
            zones.Combine(stored).Combine(cultures).Combine(hosted),
            static (spc, input) =>
            {
                var (((named, chosen), languages), isHosted) = input;
                if (isHosted
                    && AppMetadataEmitter.Emit(new DesignTimeClock(AppZone(named), AppStoredTimes(chosen)), AppCulture(languages)) is { } source)
                {
                    spc.AddSource("__RaskAppSettings.g.cs", SourceText.From(source, Encoding.UTF8));
                }
            });
    }

    private static void Emit(
        SourceProductionContext context,
        ImmutableArray<ClassFact> classes,
        ImmutableArray<string> providerRequired,
        DesignTimeClock clock,
        string? culture)
    {
        // A factory the app wrote is the one EF uses; a second one beside it would make EF pick.
        var factored = new HashSet<string>(
            classes.Where(static c => c.Kind == ClassKind.Factory).Select(static c => c.FullyQualifiedName),
            StringComparer.Ordinal);
        var required = new HashSet<string>(providerRequired, StringComparer.Ordinal);

        foreach (var fact in classes
                     .Where(c => c.Kind == ClassKind.Context && c.Context is not null && !factored.Contains(c.FullyQualifiedName))
                     .GroupBy(static c => c.FullyQualifiedName, StringComparer.Ordinal)
                     .Select(static g => g.First())
                     .OrderBy(static c => c.FullyQualifiedName, StringComparer.Ordinal))
        {
            var target = fact.Context!;
            context.AddSource(
                $"__RaskDesignTimeFactory.{HintOf(target.FullyQualifiedName)}.g.cs",
                SourceText.From(DesignTimeFactoryEmitter.Emit(target, required.Contains(target.FullyQualifiedName), clock, culture), Encoding.UTF8));
        }
    }

    private static string HintOf(string fullyQualifiedName)
    {
        var hint = new StringBuilder();
        foreach (var c in fullyQualifiedName.Replace("global::", string.Empty))
        {
            hint.Append(char.IsLetterOrDigit(c) || c == '.' ? c : '_');
        }

        return hint.ToString();
    }

    /// <summary>A context this generator could build, a factory the app wrote, or neither (null).</summary>
    private static ClassFact? Classify(GeneratorSyntaxContext ctx)
    {
        if (ctx.SemanticModel.GetDeclaredSymbol((ClassDeclarationSyntax)ctx.Node) is not INamedTypeSymbol symbol)
        {
            return null;
        }

        foreach (var implemented in symbol.AllInterfaces)
        {
            if (implemented.TypeArguments.Length == 1 && Is(implemented, FactoryInterfaceName))
            {
                return new ClassFact(
                    ClassKind.Factory, implemented.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), null);
            }
        }

        return ContextOf(symbol) is { } context ? new ClassFact(ClassKind.Context, context.FullyQualifiedName, context) : null;
    }

    private static DesignTimeContext? ContextOf(INamedTypeSymbol symbol)
    {
        if (symbol.IsAbstract || symbol.IsStatic || symbol.IsFileLocal || !IsReachable(symbol)
            || !Derives(symbol, DbContextName) || Is(symbol, RaskAppDbContextName) || Derives(symbol, RaskAppDbContextName)
            || !symbol.InstanceConstructors.Any(c => TakesOptions(c, symbol)))
        {
            return null;
        }

        var name = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var ns = symbol.ContainingNamespace is { IsGlobalNamespace: false } containing ? containing.ToDisplayString() : string.Empty;
        return new DesignTimeContext(name, ns, symbol.Name, "__Rask" + NestedName(symbol) + "DesignTimeFactory");
    }

    // Generic types cannot be closed over, and a private nested one is out of the factory's reach.
    private static bool IsReachable(INamedTypeSymbol symbol)
    {
        for (var current = symbol; current is not null; current = current.ContainingType)
        {
            if (current.IsGenericType
                || current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Derives(INamedTypeSymbol symbol, string baseName)
    {
        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            if (Is(current, baseName))
            {
                return true;
            }
        }

        return false;
    }

    // The constructor EF's own factory pattern calls: one parameter, the options for this context or for any. One the
    // generated `new` could not call cleanly — obsolete, or leaving required members unset — is no seat for it.
    private static bool TakesOptions(IMethodSymbol constructor, INamedTypeSymbol context)
    {
        if (constructor.Parameters.Length != 1
            || constructor.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal)
            || constructor.Parameters[0].Type is not INamedTypeSymbol parameter
            || HasAttribute(constructor, "System.ObsoleteAttribute")
            || (HasRequiredMembers(context) && !HasAttribute(constructor, "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute")))
        {
            return false;
        }

        return Is(parameter, DbContextOptionsName)
               || (Is(parameter, DbContextOptionsName + "`1")
                   && SymbolEqualityComparer.Default.Equals(parameter.TypeArguments[0], context));
    }

    private static bool HasAttribute(ISymbol symbol, string attributeName) =>
        symbol.GetAttributes().Any(a => a.AttributeClass is { } type && Is(type, attributeName));

    private static bool HasRequiredMembers(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetMembers().Any(static m => m is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true }))
            {
                return true;
            }
        }

        return false;
    }

    // By metadata name, so a generic type is matched without spelling its type parameter.
    private static bool IsAddRaskHost(INamedTypeSymbol host) => Is(host, AddRaskHost) || Is(host, AddRaskBuilderHost);

    private static bool Is(INamedTypeSymbol type, string metadataName)
    {
        var definition = type.OriginalDefinition;
        return definition.ContainingNamespace is { } ns
               && string.Equals(ns.ToDisplayString() + "." + definition.MetadataName, metadataName, StringComparison.Ordinal);
    }

    private static string NestedName(INamedTypeSymbol symbol) =>
        symbol.ContainingType is { } outer ? NestedName(outer) + "_" + symbol.Name : symbol.Name;

    // Cheap, syntax-only: services.AddRaskData<T>(…). The semantic check below confirms whose method it is.
    private static bool IsAddRaskDataCall(InvocationExpressionSyntax invocation) =>
        invocation.Expression is MemberAccessExpressionSyntax
        {
            Name: GenericNameSyntax { Identifier.ValueText: "AddRaskData", TypeArgumentList.Arguments.Count: 1 },
        };

    /// <summary>
    /// The context an <c>AddRaskData&lt;T&gt;(…)</c> call registers when its callback names the provider itself —
    /// <c>o =&gt; o.UseSqlServer(…)</c> — rather than through <c>UseRaskDatabase</c>; null otherwise.
    /// </summary>
    private static string? HandWiredContext(GeneratorSyntaxContext ctx)
    {
        var invocation = (InvocationExpressionSyntax)ctx.Node;
        if (ctx.SemanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method
            || method.ContainingType is not { } host || !Is(host, AddRaskDataHost)
            || method.TypeArguments.Length != 1)
        {
            return null;
        }

        var configuresFromSettings = invocation.ArgumentList.Arguments
            .SelectMany(static a => a.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
            .Any(static call => call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "UseRaskDatabase" });

        return configuresFromSettings ? null : method.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    // Cheap, syntax-only: an AddRask(…) call, or an assignment to a TimeZone. ZoneNamed confirms whose they are.
    private static bool NamesAZone(SyntaxNode node) => node switch
    {
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AddRask" } or IdentifierNameSyntax { Identifier.ValueText: "AddRask" } } => true,
        AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "TimeZone" } or IdentifierNameSyntax { Identifier.ValueText: "TimeZone" } } => true,
        _ => false,
    };

    /// <summary>
    /// The zone <c>AddRask(timeZone: …)</c> or <c>RaskAppOptions.TimeZone = …</c> names — its id when a string constant
    /// says it, a fact with no id when an expression only the running app can evaluate does — or null where the node
    /// names no zone of Rask's.
    /// </summary>
    private static ZoneFact? ZoneNamed(GeneratorSyntaxContext ctx)
    {
        IOperation? value = ctx.SemanticModel.GetOperation(ctx.Node) switch
        {
            IInvocationOperation { TargetMethod: { Name: "AddRask", ContainingType: { } host } } call when IsAddRaskHost(host) =>
                call.Arguments.FirstOrDefault(static a => a.ArgumentKind != ArgumentKind.DefaultValue && string.Equals(a.Parameter?.Name, "timeZone", StringComparison.Ordinal))?.Value,
            ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: { Name: "TimeZone", ContainingType: { } options } } } assignment
                when Is(options, RaskAppOptionsName) => assignment.Value,
            _ => null,
        };

        return value switch
        {
            null => null,
            { ConstantValue: { HasValue: true, Value: null } } => null,
            { ConstantValue: { HasValue: true, Value: string id } } => new ZoneFact(id),
            _ => new ZoneFact(null),
        };
    }

    // The one zone the app names; none where it names none, names one only the running app can work out, or names two.
    private static string? AppZone(ImmutableArray<ZoneFact> zones)
    {
        if (zones.Any(static z => z.Id is null))
        {
            return null;
        }

        var ids = zones.Select(static z => z.Id!).Distinct(StringComparer.Ordinal).ToList();
        return ids.Count == 1 ? ids[0] : null;
    }

    // Cheap, syntax-only: an AddRask(…) call, or an assignment to a StoredTimes. StoredTimesChosen confirms whose they are.
    private static bool ChoosesStoredTimes(SyntaxNode node) => node switch
    {
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AddRask" } or IdentifierNameSyntax { Identifier.ValueText: "AddRask" } } => true,
        AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "StoredTimes" } or IdentifierNameSyntax { Identifier.ValueText: "StoredTimes" } } => true,
        _ => false,
    };

    /// <summary>
    /// What <c>AddRask(storedTimes: …)</c> or <c>RaskAppOptions.StoredTimes = …</c> chooses — the member's value when a
    /// constant says it, a fact with none when only the running app can evaluate it — or null where the node chooses
    /// nothing of Rask's.
    /// </summary>
    private static StoredTimesFact? StoredTimesChosen(GeneratorSyntaxContext ctx)
    {
        IOperation? value = ctx.SemanticModel.GetOperation(ctx.Node) switch
        {
            IInvocationOperation { TargetMethod: { Name: "AddRask", ContainingType: { } host } } call when IsAddRaskHost(host) =>
                call.Arguments.FirstOrDefault(static a => a.ArgumentKind != ArgumentKind.DefaultValue && string.Equals(a.Parameter?.Name, "storedTimes", StringComparison.Ordinal))?.Value,
            ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: { Name: "StoredTimes", ContainingType: { } options } } } assignment
                when Is(options, RaskAppOptionsName) => assignment.Value,
            _ => null,
        };

        // AddRask's StoredTimes? takes the constant through a conversion to the nullable, which has no value of its own.
        while (value is IConversionOperation { Operand: var operand, ConstantValue.HasValue: false })
        {
            value = operand;
        }

        return value switch
        {
            null => null,
            { ConstantValue: { HasValue: true, Value: null } } => null,
            { ConstantValue: { HasValue: true, Value: int chosen } } => new StoredTimesFact(chosen),
            _ => new StoredTimesFact(null),
        };
    }

    // The one choice the app makes: unset (appsettings.json's) where it makes none, unknown where it makes one only the running app can work
    // out, or two different ones.
    private static DesignTimeStoredTimes AppStoredTimes(ImmutableArray<StoredTimesFact> choices)
    {
        if (choices.Any(static c => c.Value is null))
        {
            return DesignTimeStoredTimes.Unknown;
        }

        var values = choices.Select(static c => c.Value!.Value).Distinct().ToList();
        return values.Count switch
        {
            0 => DesignTimeStoredTimes.Unset,
            1 => values[0] == (int)DesignTimeStoredTimes.Local ? DesignTimeStoredTimes.Local : DesignTimeStoredTimes.Utc,
            _ => DesignTimeStoredTimes.Unknown,
        };
    }

    // Cheap, syntax-only: an AddRask(…) call, or an Add to a Cultures list. CultureNamed confirms whose they are.
    private static bool NamesACulture(SyntaxNode node) =>
        node is InvocationExpressionSyntax { Expression: var callee } && (Named(callee, "AddRask") || AddsToCultures(callee));

    private static bool AddsToCultures(ExpressionSyntax callee) =>
        callee is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add", Expression: var list } && Named(list, "Cultures");

    private static bool Named(ExpressionSyntax expression, string name) => expression switch
    {
        MemberAccessExpressionSyntax member => string.Equals(member.Name.Identifier.ValueText, name, StringComparison.Ordinal),
        IdentifierNameSyntax identifier => string.Equals(identifier.Identifier.ValueText, name, StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>
    /// The language <c>AddRask(culture: …)</c> or <c>RaskAppOptions.Cultures.Add(…)</c> names — its tag when a
    /// <c>Culture</c> member says it (<c>Culture.Hu</c>), a fact with none when only the running app can evaluate it — or
    /// null where the node names no language of Rask's.
    /// </summary>
    private static CultureFact? CultureNamed(GeneratorSyntaxContext ctx)
    {
        var (value, listed) = ctx.SemanticModel.GetOperation(ctx.Node) switch
        {
            IInvocationOperation { TargetMethod: { Name: "AddRask", ContainingType: { } host } } call when IsAddRaskHost(host) =>
                (call.Arguments.FirstOrDefault(static a => a.ArgumentKind != ArgumentKind.DefaultValue && string.Equals(a.Parameter?.Name, "culture", StringComparison.Ordinal))?.Value, false),
            IInvocationOperation
            {
                TargetMethod.Name: "Add",
                Instance: IPropertyReferenceOperation { Property: { Name: "Cultures", ContainingType: { } options } },
                Arguments.Length: 1,
            } add when Is(options, RaskAppOptionsName) => (add.Arguments[0].Value, true),
            _ => ((IOperation?)null, false),
        };

        return value switch
        {
            null => null,
            { ConstantValue: { HasValue: true, Value: null } } => null,
            // `Culture.Hu`, `Culture.EnGB`: the tag is read back off the member's name.
            IPropertyReferenceOperation { Property: { IsStatic: true, ContainingType: { } culture } member }
                when string.Equals(culture.ToDisplayString(), CultureMembers.TypeName, StringComparison.Ordinal)
                => new CultureFact(CultureMembers.TagOf(member.Name), listed),
            _ => new CultureFact(null, listed),
        };
    }

    // The one language the app's code names: AddRask's, or the first a RaskApp lists, which is its default. None where it
    // names none, names one only the running app can work out, or names two — configuration then says it.
    private static string? AppCulture(ImmutableArray<CultureFact> cultures)
    {
        if (cultures.Any(static c => c.Tag is null))
        {
            return null;
        }

        var named = cultures.Where(static c => !c.Listed).Select(static c => c.Tag!)
            .Concat(cultures.Where(static c => c.Listed).Select(static c => c.Tag!).Take(1))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return named.Count == 1 ? named[0] : null;
    }

    private enum ClassKind
    {
        Context,
        Factory,
    }

    /// <summary>A zone the app's code names: its id, or null where only the running app can evaluate it.</summary>
    private sealed record ZoneFact(string? Id);

    /// <summary>
    /// A language the app's code names: its tag, or null where only the running app can evaluate it; and whether it is an
    /// entry of a RaskApp's <c>Cultures</c> list, whose first is the default, rather than <c>AddRask</c>'s one.
    /// </summary>
    private sealed record CultureFact(string? Tag, bool Listed);

    /// <summary>A choice of how moments are stored the app's code makes: its value, or null where only the running app can evaluate it.</summary>
    private sealed record StoredTimesFact(int? Value);

    /// <summary>What one class declaration is to this generator: a context to build, or a factory the app wrote for one.</summary>
    private sealed record ClassFact(ClassKind Kind, string FullyQualifiedName, DesignTimeContext? Context);
}
