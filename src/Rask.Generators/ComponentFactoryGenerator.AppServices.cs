using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Generators;

// The app's own classes a page or a component asks for in its constructor, registered for it.
//
// `public sealed partial class OpsPage(OpsStats stats) : Component` needs nothing in Program.cs: OpsStats is the app's
// own concrete class, so this writes `TryAddScoped<OpsStats>()` into a per-assembly [ModuleInitializer] that hands it to
// Rask.Core's AppServiceRegistry, which the host applies after everything Program.cs said (so a registration the app
// wrote itself wins). The same holds for what such a class asks for in turn — transitively, by the same rules.
//
// What is NOT registered, and why — each would change what an existing registration or an existing kind means:
//   * an interface or an abstract class: there is no one class to register for it. When it is the app's own and nothing
//     in the compilation registers it, RASK367 says what to add,
//   * a record, a struct, a generic, a static or abstract class: a value, a DTO or a template, not a service,
//   * a class whose base chain leaves the app — a DbContext, an aggregate, a value object, a component, an exception:
//     the framework builds those its own way,
//   * a class implementing one of Rask's interfaces (a handler, a job): its battery registers it,
//   * a type from another assembly — the framework's, the BCL's, a package's: its owner registers it,
//   * a type another generator writes (a read face): this generator cannot see it, and it is never a service.
public sealed partial class ComponentFactoryGenerator
{
    private const string AppServiceRegistryFullName = "Rask.Core.AppServiceRegistry";
    private const string AppServicesClass = "__RaskAppServices";

    /// <summary>RASK367: A constructor asks for an interface nothing registers.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public interface IPriceList
    /// {
    ///     decimal Of(string sku);
    /// }
    ///
    /// public sealed partial class PricePage(IPriceList prices) : Component   // RASK367
    /// {
    ///     protected override Component? Render() => P[prices.Of("tea").ToString()];
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class PriceList
    /// {
    ///     public decimal Of(string sku) => 1m;
    /// }
    ///
    /// public sealed partial class PricePage(PriceList prices) : Component
    /// {
    ///     private decimal _price;
    ///
    ///     protected override Component? Render() => Button.OnClick(() => _price = prices.Of("tea"))[$"Tea: {_price}"];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask367 = new(
        "RASK367",
        "A constructor asks for an interface nothing registers",
        "'{0}' asks for '{1}', an {2} of the app that nothing registers, so Rask cannot build it — add "
        + "app.Services.AddScoped<{1}, YourImplementation>() to Program.cs",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "Rask registers the app's own concrete classes a page or a component asks for in its constructor, "
                     + "and what those ask for in turn. An interface or an abstract class has no one class to register, "
                     + "so it has to be registered in Program.cs. Reported only for the app's own interfaces, and only "
                     + "when no Add…/TryAdd… call in the compilation names it; the framework's and packages' interfaces "
                     + "are registered by their owners.",
        helpLinkUri: DiagnosticHelp.Link("RASK367"));

    // What one class declaration asks for: the classes to register, and the interfaces to report when nothing registers
    // them. Strings and locations only, so the incremental cache compares by value.
    private sealed record ServiceRequests(EquatableArray<ServiceNode> Register, EquatableArray<AbstractRequest> Abstract);

    // One class to register, and the app classes its constructor asks for — the edges RASK371 walks for a cycle. Left
    // empty for a class with more than one public constructor: which one the container takes is its call, not ours.
    private sealed record ServiceNode(string Fqn, string Name, SymbolLocation? Location, EquatableArray<string> Dependencies);

    private sealed record AbstractRequest(string TypeFqn, string DefinitionFqn, string Type, string Kind, string Requester,
        SymbolLocation? Location);

    private static void RegisterAppServices(IncrementalGeneratorInitializationContext context)
    {
        var requests = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, ct) => RequestsOf(ctx, ct))
            .Where(static r => r is not null)
            .Collect();

        var registered = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is InvocationExpressionSyntax invocation && IsRegistrationName(invocation),
                static (ctx, ct) => RegisteredBy(ctx, ct))
            .Where(static r => r.Count > 0)
            .Collect();

        var enabled = context.CompilationProvider.Combine(context.AnalyzerConfigOptionsProvider)
            .Select(static (pair, _) => AppServicesEnabled(pair.Left, pair.Right));

        context.RegisterSourceOutput(requests.Combine(registered).Combine(enabled),
            static (spc, t) => EmitAppServices(spc, t.Left.Left, t.Left.Right, t.Right));
    }

    // On unless the project says RaskAppServices=false (Rask's own shipped libraries do), and only against a Rask.Core
    // that has the registry.
    private static bool AppServicesEnabled(Compilation compilation, AnalyzerConfigOptionsProvider options)
    {
        if (options.GlobalOptions.TryGetValue("build_property.RaskAppServices", out var on)
            && string.Equals(on.Trim(), "false", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return compilation.GetTypeByMetadataName(AppServiceRegistryFullName) is not null;
    }

    private static ServiceRequests? RequestsOf(GeneratorSyntaxContext ctx, System.Threading.CancellationToken ct)
    {
        if (ctx.SemanticModel.GetDeclaredSymbol(ctx.Node, ct) is not INamedTypeSymbol symbol
            || symbol.IsAbstract
            || !ComponentSymbols.InheritsFromComponent(symbol))
        {
            return null;
        }

        var app = ctx.SemanticModel.Compilation.Assembly;
        var register = new List<ServiceNode>();
        var abstracts = new List<AbstractRequest>();
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        Walk(symbol, app, register, abstracts, seen, ct);
        return register.Count == 0 && abstracts.Count == 0
            ? null
            : new ServiceRequests(new EquatableArray<ServiceNode>(register), new EquatableArray<AbstractRequest>(abstracts));
    }

    // Every parameter of every public constructor of `requester`; an app class found there is registered and walked in
    // its turn. `seen` stops a cycle — which RASK371 reports, and the container too should one get past it.
    private static void Walk(INamedTypeSymbol requester, IAssemblySymbol app, List<ServiceNode> register,
        List<AbstractRequest> abstracts, HashSet<ITypeSymbol> seen, System.Threading.CancellationToken ct)
    {
        foreach (var ctor in requester.InstanceConstructors)
        {
            ct.ThrowIfCancellationRequested();
            if (ctor.DeclaredAccessibility != Accessibility.Public)
            {
                continue;
            }

            foreach (var parameter in ctor.Parameters)
            {
                if (parameter.HasExplicitDefaultValue || IsKeyed(parameter) || parameter.Type is not INamedTypeSymbol type)
                {
                    continue;
                }

                if (IsAppService(type, app))
                {
                    if (seen.Add(type))
                    {
                        register.Add(new ServiceNode(
                            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                            type.ToDisplayString(),
                            SymbolLocation.From(type),
                            DependenciesOf(type, app)));
                        Walk(type, app, register, abstracts, seen, ct);
                    }
                }
                else if (IsAppAbstraction(type, app))
                {
                    abstracts.Add(new AbstractRequest(
                        type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                        type.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                        type.ToDisplayString(),
                        type.TypeKind == TypeKind.Interface ? "interface" : "abstract class",
                        requester.ToDisplayString(),
                        SymbolLocation.From(parameter)));
                }
            }
        }
    }

    // The app classes `type` asks for, when it has the one public constructor the container must take.
    private static EquatableArray<string> DependenciesOf(INamedTypeSymbol type, IAssemblySymbol app)
    {
        var constructors = type.InstanceConstructors.Where(static c => c.DeclaredAccessibility == Accessibility.Public).ToList();
        return constructors.Count != 1
            ? new EquatableArray<string>([])
            : new EquatableArray<string>(constructors[0].Parameters
                .Where(p => !p.HasExplicitDefaultValue && !IsKeyed(p) && p.Type is INamedTypeSymbol named && IsAppService(named, app))
                .Select(static p => p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
                .Distinct(StringComparer.Ordinal));
    }

    // [FromKeyedServices] or [ServiceKey]: the container answers it from a key, which is the app's to register.
    private static bool IsKeyed(IParameterSymbol parameter) =>
        parameter.GetAttributes().Any(static a => a.AttributeClass?.Name is "FromKeyedServicesAttribute" or "ServiceKeyAttribute");

    /// <summary>Whether <paramref name="type" /> is an app class Rask registers for the constructor that asks for it.</summary>
    private static bool IsAppService(INamedTypeSymbol type, IAssemblySymbol app)
    {
        if (type is not { TypeKind: TypeKind.Class, IsAbstract: false, IsStatic: false, IsRecord: false, IsGenericType: false }
            || !SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, app)
            || !type.Locations.Any(static l => l.IsInSource)
            || !IsReachableFromGeneratedCode(type)
            || !type.InstanceConstructors.Any(static c => c.DeclaredAccessibility == Accessibility.Public))
        {
            return false;
        }

        // Its whole base chain is the app's, down to object: a DbContext, an aggregate, a value object, a component or an
        // exception is built by the framework its own way.
        for (var b = type.BaseType; b is not null && b.SpecialType != SpecialType.System_Object; b = b.BaseType)
        {
            if (!SymbolEqualityComparer.Default.Equals(b.ContainingAssembly, app))
            {
                return false;
            }
        }

        // A handler, a job, a listener: its battery registers it.
        return !type.AllInterfaces.Any(static i => IsRaskNamespace(i.ContainingNamespace));
    }

    /// <summary>Whether <paramref name="type" /> is the app's own interface or abstract class.</summary>
    private static bool IsAppAbstraction(INamedTypeSymbol type, IAssemblySymbol app) =>
        (type.TypeKind == TypeKind.Interface || type is { TypeKind: TypeKind.Class, IsAbstract: true, IsStatic: false })
        && SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, app)
        && type.Locations.Any(static l => l.IsInSource);

    private static bool IsRaskNamespace(INamespaceSymbol? ns)
    {
        var name = ns?.ToDisplayString() ?? string.Empty;
        return string.Equals(name, "Rask", StringComparison.Ordinal) || name.StartsWith("Rask.", StringComparison.Ordinal);
    }

    // The generated class sits at the top of the same assembly: a private or protected nested class is out of its reach.
    private static bool IsReachableFromGeneratedCode(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? t = type; t is not null; t = t.ContainingType)
        {
            if (t.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal))
            {
                return false;
            }
        }

        return true;
    }

    // services.AddScoped<IX, X>(), TryAddSingleton(typeof(IX), …), AddHttpClient<IX, X>(), ServiceDescriptor.Scoped<…>():
    // anything that looks like a registration, read by name so the scan binds only what may matter.
    private static bool IsRegistrationName(InvocationExpressionSyntax invocation)
    {
        var name = invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => null,
        };

        return name is not null
               && (name.StartsWith("Add", StringComparison.Ordinal) || name.StartsWith("TryAdd", StringComparison.Ordinal)
                   || name is "Scoped" or "Singleton" or "Transient" or "Describe" or "KeyedScoped" or "KeyedSingleton"
                       or "KeyedTransient" or "Replace");
    }

    // The types a registration call names: its type arguments and its typeof(…) arguments, each as itself and as its
    // generic definition.
    private static EquatableArray<string> RegisteredBy(GeneratorSyntaxContext ctx, System.Threading.CancellationToken ct)
    {
        var invocation = (InvocationExpressionSyntax)ctx.Node;
        var named = new List<string>();

        var typeArguments = invocation.Expression switch
        {
            MemberAccessExpressionSyntax { Name: GenericNameSyntax generic } => generic.TypeArgumentList.Arguments,
            GenericNameSyntax generic => generic.TypeArgumentList.Arguments,
            _ => default,
        };

        foreach (var argument in typeArguments)
        {
            Add(ctx.SemanticModel.GetTypeInfo(argument, ct).Type);
        }

        foreach (var argument in invocation.ArgumentList.Arguments)
        {
            if (argument.Expression is TypeOfExpressionSyntax typeOf)
            {
                Add(ctx.SemanticModel.GetTypeInfo(typeOf.Type, ct).Type);
            }
        }

        return new EquatableArray<string>(named);

        void Add(ITypeSymbol? type)
        {
            if (type is INamedTypeSymbol { TypeKind: not TypeKind.Error } t)
            {
                named.Add(t.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
                named.Add(t.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
            }
        }
    }

    private static void EmitAppServices(SourceProductionContext spc, ImmutableArray<ServiceRequests?> requests,
        ImmutableArray<EquatableArray<string>> registered, bool enabled)
    {
        if (!enabled)
        {
            return;
        }

        var named = new HashSet<string>(registered.SelectMany(static r => r), StringComparer.Ordinal);
        var reported = new HashSet<(string, string, int)>();
        foreach (var request in requests.SelectMany(static r => r!.Abstract))
        {
            if (named.Contains(request.TypeFqn) || named.Contains(request.DefinitionFqn)
                || !reported.Add((request.TypeFqn, request.Location?.FilePath ?? string.Empty, request.Location?.Start ?? -1)))
            {
                continue;
            }

            spc.ReportDiagnostic(Diagnostic.Create(Rask367, request.Location?.ToLocation() ?? Location.None,
                request.Requester, request.Type, request.Kind));
        }

        var nodes = requests.SelectMany(static r => r!.Register).ToList();
        ReportCycles(spc, nodes, named);

        var register = nodes.Select(static n => n.Fqn).Distinct(StringComparer.Ordinal)
            .OrderBy(static t => t, StringComparer.Ordinal).ToList();
        if (register.Count == 0)
        {
            return;
        }

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("// The app's own classes its pages and components ask for in their constructors: registered here, so");
        sb.AppendLine("// Program.cs says nothing about them. TryAdd — a registration the app writes itself wins.");
        sb.AppendLine("#nullable enable");
        sb.AppendLine();
        sb.Append("internal static class ").AppendLine(AppServicesClass);
        sb.AppendLine("{");
        sb.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        sb.AppendLine("    internal static void Init() =>");
        sb.Append("        global::Rask.Core.AppServiceRegistry.Replace(typeof(").Append(AppServicesClass)
            .AppendLine("), static services =>");
        sb.AppendLine("        {");
        foreach (var type in register)
        {
            sb.Append("            global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<")
                .Append(type).AppendLine(">(services);");
        }

        sb.AppendLine("        });");
        sb.AppendLine("}");

        spc.AddSource(AppServicesClass + ".g.cs", SourceText.From(sb.ToString(), Encoding.UTF8));
    }
}
