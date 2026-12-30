using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Rask.Generators.Interception;

namespace Rask.Generators.Shutdown;

/// <summary>
///     Writes one interceptor per <c>[Uninterruptible]</c> method: it begins the call in <c>UninterruptibleCalls</c>,
///     calls the method — by name where generated code may, else through an <c>[UnsafeAccessor]</c> — and ends the call
///     once the method has returned, or once its task has ended.
/// </summary>
internal static class HeldCallEmitter
{
    public const string Namespace = "Rask.Generated.Uninterruptible";

    private const string Calls = "global::Rask.Core.Shutdown.UninterruptibleCalls";

    public static string Emit(IEnumerable<IGrouping<string, HeldCall>> methods) =>
        InterceptorSource.Write(
            Namespace,
            "A call to an [Uninterruptible] method counts as running until it has returned, wherever it is written:\n"
            + "a stopping host waits for it, `.OnClick(() => printers.Restart(id))` included.",
            methods,
            call => call.Scope,
            Class);

    private static string Class(IReadOnlyList<IGrouping<string, HeldCall>> methods, int index)
    {
        var sb = new StringBuilder();
        sb.AppendLine("file static class UninterruptibleMethods");
        sb.AppendLine("{");
        foreach (var method in methods)
        {
            EmitMethod(sb, method.First(), method.Select(call => call.Intercepts!), index++);
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    // The method by name: on the receiver, or on its type when it is static.
    private static string DirectCall(HeldCall method, IEnumerable<string> arguments)
    {
        var on = method.IsStatic ? method.ContainingType.TrimEnd('?') : "@this";
        return on + "." + method.Name + "(" + string.Join(", ", arguments) + ")";
    }

    // The method through its [UnsafeAccessor], which takes the receiver first (null for a static method).
    private static string AccessorCall(HeldCall method, string n, IEnumerable<string> arguments)
    {
        var receiver = method.IsStatic ? "null" : "@this";
        return "Call" + n + "(" + string.Join(", ", new[] { receiver }.Concat(arguments)) + ")";
    }

    private static void EmitMethod(StringBuilder sb, HeldCall method, IEnumerable<string> intercepts, int index)
    {
        var n = index.ToString(CultureInfo.InvariantCulture);
        var parameters = method.Parameters.ToList();
        var signature = string.Join(", ", (method.IsStatic ? [] : new[] { "this " + method.ContainingType + " @this" })
            .Concat(parameters.Select(p => p.Modifier + p.Type + " " + p.Name)));
        var arguments = parameters.Select(p => p.ArgumentModifier + p.Name).ToList();
        var call = method.Direct ? DirectCall(method, arguments) : AccessorCall(method, n, arguments);

        sb.AppendLine();
        foreach (var attribute in intercepts)
        {
            sb.Append("    ").AppendLine(attribute);
        }

        sb.Append("    internal static ").Append(method.Awaits ? "async " : string.Empty).Append(method.ReturnType).Append(' ')
            .Append(method.Name).Append(n).Append('(').Append(signature).AppendLine(")");
        sb.AppendLine("    {");
        sb.Append("        using var __call = ").Append(Calls).Append(".Begin(\"").Append(method.ShortName).AppendLine("\");");
        if (method.Awaits)
        {
            var returns = method.ReturnType.Contains('<') ? "return await " : "await ";
            sb.Append("        ").Append(returns).Append(call).AppendLine(".ConfigureAwait(false);");
        }
        else
        {
            sb.Append("        ").Append(method.Returns == InterceptedReturn.Void ? string.Empty : "return ").Append(call).AppendLine(";");
        }

        sb.AppendLine("    }");
        if (method.Direct)
        {
            return;
        }

        var accessorSignature = string.Join(", ", new[] { method.ContainingType.TrimEnd('?') + (method.IsStatic ? "? @this" : " @this") }
            .Concat(parameters.Select(p => p.Modifier.Replace("params ", string.Empty) + p.Type + " " + p.Name)));
        sb.AppendLine();
        sb.Append("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.")
            .Append(method.IsStatic ? "StaticMethod" : "Method").Append(", Name = \"").Append(method.Name).AppendLine("\")]");
        sb.Append("    private static extern ").Append(method.ReturnType).Append(" Call").Append(n).Append('(').Append(accessorSignature)
            .AppendLine(");");
    }
}
