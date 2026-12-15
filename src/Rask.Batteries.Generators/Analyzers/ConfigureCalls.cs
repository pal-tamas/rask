using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     Reads the calls of an entity's <c>Configure</c>: a chain of EF Core (or Rask.Data) builder calls made on an
///     <c>EntityTypeBuilder&lt;T&gt;</c>, written as instance or as extension methods alike.
/// </summary>
internal static class ConfigureCalls
{
    private const string BuildersNamespace = "Microsoft.EntityFrameworkCore.Metadata.Builders";

    /// <summary>The receiver of a call, written as an instance call or as an extension method's first argument.</summary>
    public static IOperation? Receiver(IInvocationOperation call) =>
        Unwrapped(call.Instance ?? (call.TargetMethod.IsExtensionMethod && call.Arguments.Length > 0 ? call.Arguments[0].Value : null));

    /// <summary>The operation under its implicit conversions.</summary>
    public static IOperation? Unwrapped(IOperation? operation)
    {
        while (operation is IConversionOperation { IsImplicit: true } conversion)
        {
            operation = conversion.Operand;
        }

        return operation;
    }

    /// <summary>The call's <paramref name="ordinal" />th argument after its receiver, whether it is an instance or an extension method.</summary>
    public static IOperation? Argument(IInvocationOperation call, int ordinal)
    {
        var at = ordinal + ReceiverCount(call);
        return call.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == at)?.Value;
    }

    /// <summary>An extension method takes its receiver as its first parameter.</summary>
    public static int ReceiverCount(IInvocationOperation call) => call.TargetMethod.IsExtensionMethod ? 1 : 0;

    /// <summary>What an expression lambda returns: <c>x.A</c> of <c>x =&gt; x.A</c>.</summary>
    public static IOperation? Returned(IAnonymousFunctionOperation? lambda) =>
        lambda?.Body.Operations.Length == 1 && lambda.Body.Operations[0] is IReturnOperation { ReturnedValue: { } body } ? body : null;

    /// <summary>The lambda an argument is, whether passed as a delegate or as an expression tree.</summary>
    public static IAnonymousFunctionOperation? Lambda(IOperation? operation) => Unwrapped(operation) switch
    {
        IDelegateCreationOperation { Target: IAnonymousFunctionOperation lambda } => lambda,
        IAnonymousFunctionOperation lambda => lambda,
        _ => null,
    };

    /// <summary>A value object of several members: several columns, which no one-column index or attribute stands for.</summary>
    public static bool HoldsSeveral(ITypeSymbol type) =>
        type is INamedTypeSymbol { IsRecord: true } record &&
        record.InstanceConstructors.Any(static c => c.Parameters.Length > 1 && !c.IsImplicitlyDeclared);

    /// <summary>The entity of the <c>EntityTypeBuilder&lt;T&gt;</c> <paramref name="operation" /> is, or null.</summary>
    public static INamedTypeSymbol? Builder(IOperation? operation) =>
        operation?.Type is INamedTypeSymbol { Name: "EntityTypeBuilder", TypeArguments.Length: 1 } builder &&
        builder.TypeArguments[0] is INamedTypeSymbol entity &&
        string.Equals(builder.ContainingNamespace?.ToDisplayString(), BuildersNamespace, StringComparison.Ordinal)
            ? entity
            : null;
}
