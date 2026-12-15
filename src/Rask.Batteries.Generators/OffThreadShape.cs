using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     Reads an <c>[OffThread]</c> method: which of its parameters cross to the worker and in what encoding, which the
///     worker has of its own, and why it cannot run there at all.
/// </summary>
internal static class OffThreadShape
{
    /// <summary>How a signature names a type: from the root, nullability included.</summary>
    public static readonly SymbolDisplayFormat Signature = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>Whether <paramref name="method" /> carries <c>[OffThread]</c> (<c>Rask.OffThreadAttribute</c>).</summary>
    public static bool Marked(IMethodSymbol method) =>
        method.GetAttributes().Any(static a => Is(a.AttributeClass, "Rask", "OffThreadAttribute"));

    /// <summary>The method as a person reads it: <c>Demo.Workbooks.Read(byte[], int)</c>.</summary>
    public static string Key(IMethodSymbol method) =>
        method.ContainingType.ToDisplayString() + "." + method.Name
        + "(" + string.Join(", ", method.Parameters.Select(static p => p.Type.ToDisplayString())) + ")";

    /// <summary>Reads <paramref name="method" />, its wire shapes classified only when it has no other problem.</summary>
    public static OffThreadMethod Describe(IMethodSymbol method, Compilation compilation)
    {
        var problem = Problem(method, compilation);
        string? wireProblem = null;
        var parameters = new List<OffThreadParameter>(method.Parameters.Length);
        foreach (var parameter in method.Parameters)
        {
            var (read, unencodable) = Parameter(parameter, problem is null, compilation);
            parameters.Add(read);
            wireProblem ??= unencodable;
        }

        var resultType = (method.ReturnType as INamedTypeSymbol) is { IsGenericType: true } task ? task.TypeArguments[0] : null;
        var returnsFile = resultType is not null && IsFileDownload(resultType);
        WireType? result = null;
        if (problem is null && resultType is not null && !returnsFile)
        {
            result = WireShape.Classify(resultType, allowFile: false, compilation: compilation, unwrapValues: true);
            if (result.Kind == WireKind.Unsupported)
            {
                wireProblem ??= $"its result type '{resultType.ToDisplayString()}' cannot be encoded: {result.Reason}";
                result = null;
            }
        }

        return new OffThreadMethod(
            Key(method),
            method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            method.Name,
            method.ReturnType.ToDisplayString(Signature),
            resultType?.ToDisplayString(Signature),
            resultType?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            result,
            returnsFile,
            new EquatableArray<OffThreadParameter>(parameters),
            problem,
            problem is null ? wireProblem : null);
    }

    // One parameter: its role, and — carried, on a method with no other problem — its wire shape, or why it has none.
    private static (OffThreadParameter Parameter, string? WireProblem) Parameter(
        IParameterSymbol parameter, bool classify, Compilation compilation)
    {
        var role = RoleOf(parameter.Type);
        WireType? wire = null;
        string? wireProblem = null;
        if (role == OffThreadRole.Carried && classify)
        {
            wire = WireShape.Classify(
                parameter.Type, WireShape.IsRemoteFile(parameter.Type), compilation: compilation, unwrapValues: true);
            if (wire.Kind == WireKind.Unsupported)
            {
                wireProblem = $"its parameter '{parameter.Name}' cannot be encoded: {wire.Reason}";
                wire = null;
            }
        }

        return (new OffThreadParameter(
            "@" + parameter.Name,
            Pascal(parameter.Name),
            parameter.Name,
            parameter.Type.ToDisplayString(Signature),
            role == OffThreadRole.Service ? parameter.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) : null,
            role,
            wire,
            WireShape.IsRequired(parameter.Type)), wireProblem);
    }

    // What keeps the worker from running it, or the interceptor from reaching it — the end of RASK123's sentence.
    private static string? Problem(IMethodSymbol method, Compilation compilation) =>
        Kind(method)
        ?? Returns(method)
        ?? ParameterProblem(method)
        ?? Reach(method, compilation)
        ?? Clash(method);

    private static string? Kind(IMethodSymbol method)
    {
        if (method.MethodKind != MethodKind.Ordinary)
        {
            return "it is not an ordinary method — put [OffThread] on a static method of a class";
        }

        if (!method.IsStatic)
        {
            return "it is an instance method, and the worker has no instance to call it on — make it static, and pass it "
                   + "what it reads";
        }

        if (method.IsExtensionMethod)
        {
            return "it is an extension method — take the value as an ordinary parameter";
        }

        return method.IsGenericMethod || method.ContainingType.IsGenericType
            ? "it is generic, and the worker needs one encoding for each call — write a method for each type"
            : null;
    }

    private static string? Returns(IMethodSymbol method)
    {
        var definition = method.ReturnType.OriginalDefinition.ToDisplayString();
        if (definition is "System.Threading.Tasks.Task" or "System.Threading.Tasks.Task<TResult>")
        {
            return null;
        }

        var returned = method.ReturnsVoid ? "void" : method.ReturnType.ToDisplayString();
        return $"it returns '{returned}', which the page cannot wait for while the worker runs it — return Task or Task<T>";
    }

    private static string? ParameterProblem(IMethodSymbol method)
    {
        foreach (var parameter in method.Parameters)
        {
            if (parameter.RefKind != RefKind.None || parameter.Type.IsRefLikeType)
            {
                return $"its parameter '{parameter.Name}' is passed by reference, and the worker runs in another runtime — "
                       + "pass it by value and return what the method works out";
            }

            if (CallShapeError(parameter.Type))
            {
                return $"the type of its parameter '{parameter.Name}' is made by another generator and cannot be named from "
                       + "generated code — declare the type yourself";
            }

            if (CqrsCodecGenerator.PageOnly(parameter.Type) is { } service)
            {
                return $"its parameter '{parameter.Name}' is '{service}', which exists only on the page — pass what the "
                       + "method needs, and do the page's part with its result";
            }
        }

        var tokens = method.Parameters.Where(static p => IsCancellationToken(p.Type)).ToList();
        if (tokens.Count > 1 || (tokens.Count == 1 && !SymbolEqualityComparer.Default.Equals(tokens[0], method.Parameters[method.Parameters.Length - 1])))
        {
            return $"its CancellationToken '{tokens[0].Name}' is not its one last parameter — take a single token, last";
        }

        return CallShapeError(method.ReturnType)
            ? "its result type is made by another generator and cannot be named from generated code — declare the type yourself"
            : null;
    }

    // The interceptor and the worker's contract call the method from generated code in the calling assembly.
    private static string? Reach(IMethodSymbol method, Compilation compilation) =>
        compilation.IsSymbolAccessibleWithin(method, compilation.Assembly)
            ? null
            : "it is private, and the call the build writes for it cannot reach it — make it internal or public";

    // One call takes one interceptor.
    private static string? Clash(IMethodSymbol method)
    {
        foreach (var attribute in method.GetAttributes().Select(static a => a.AttributeClass))
        {
            if (Is(attribute, "Rask.Core", "UninterruptibleAttribute"))
            {
                return "it is also [Uninterruptible], and a call takes one interceptor — call an [Uninterruptible] method "
                       + "from it instead";
            }

            if (attribute?.Name is "AuthorizeAttribute" || CqrsCodecGenerator.IsUnreadAuthorization(attribute))
            {
                return $"it carries [{Short(attribute!.Name)}], and the worker has no signed-in user to check — "
                       + "check on the page before the call";
            }
        }

        return null;
    }

    private static string Short(string attribute) =>
        attribute.EndsWith("Attribute", StringComparison.Ordinal) ? attribute.Substring(0, attribute.Length - "Attribute".Length) : attribute;

    // What the worker resolves of its own (OffThreadHost.Services): an HttpClient on the page's origin and console logging.
    private static OffThreadRole RoleOf(ITypeSymbol type)
    {
        if (IsCancellationToken(type))
        {
            return OffThreadRole.Cancellation;
        }

        var definition = type.OriginalDefinition;
        var service = Is(definition as INamedTypeSymbol, "System.Net.Http", "HttpClient")
                      || Is(definition as INamedTypeSymbol, "Microsoft.Extensions.Logging", "ILoggerFactory")
                      || (Is(definition as INamedTypeSymbol, "Microsoft.Extensions.Logging", "ILogger")
                          && definition is INamedTypeSymbol { Arity: 1 });
        return service ? OffThreadRole.Service : OffThreadRole.Carried;
    }

    private static bool IsCancellationToken(ITypeSymbol type) =>
        Is(type as INamedTypeSymbol, "System.Threading", "CancellationToken");

    private static bool CallShapeError(ITypeSymbol type) =>
        type switch
        {
            IErrorTypeSymbol => true,
            IArrayTypeSymbol array => CallShapeError(array.ElementType),
            INamedTypeSymbol named => named.TypeArguments.Any(CallShapeError),
            _ => false,
        };

    // FileDownload lives in Rask.Wire: a file the worker hands back crosses as the answer's blob.
    private static bool IsFileDownload(ITypeSymbol type) =>
        Is(type as INamedTypeSymbol, "Rask.Wire", "FileDownload");

    private static string Pascal(string name) =>
        name.Length == 0 || char.IsUpper(name[0]) ? name : char.ToUpperInvariant(name[0]) + name.Substring(1);

    private static bool Is(INamedTypeSymbol? type, string ns, string name) =>
        type is not null
        && string.Equals(type.Name, name, StringComparison.Ordinal)
        && string.Equals(type.ContainingNamespace?.ToDisplayString(), ns, StringComparison.Ordinal);
}
