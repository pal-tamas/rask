using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Rask.Generators.Interception;

namespace Rask.Generators.Authorization;

/// <summary>
///     Writes one interceptor per guarded method: it asks <c>HandlerAccess</c> about the person, then calls the
///     method through an <c>[UnsafeAccessor]</c>, so a private handler is reachable without reflection.
/// </summary>
internal static class GuardedCallEmitter
{
    public const string Namespace = "Rask.Generated.Authorization";

    private const string Access = "global::Rask.Core.Authorization.HandlerAccess";

    public static string Emit(IEnumerable<IGrouping<string, GuardedCall>> methods) =>
        InterceptorSource.Write(
            Namespace,
            "A call to a component method with [Authorize] checks the person first, wherever it is written:\n"
            + "`.OnClick(() => Remove())` is held to Remove's rule exactly as `.OnClick(Remove)` is.",
            methods,
            call => call.Scope,
            Class);

    private static string Class(IReadOnlyList<IGrouping<string, GuardedCall>> methods, int index)
    {
        var sb = new StringBuilder();
        sb.AppendLine("file static class GuardedHandlers");
        sb.AppendLine("{");
        sb.AppendLine("    private const global::System.Reflection.BindingFlags Declared =");
        sb.AppendLine("        global::System.Reflection.BindingFlags.DeclaredOnly | global::System.Reflection.BindingFlags.Instance");
        sb.AppendLine("        | global::System.Reflection.BindingFlags.Static | global::System.Reflection.BindingFlags.Public");
        sb.AppendLine("        | global::System.Reflection.BindingFlags.NonPublic;");
        foreach (var method in methods)
        {
            EmitMethod(sb, method.First(), method.Select(call => call.Intercepts!), index++);
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    private static void EmitMethod(StringBuilder sb, GuardedCall method, IEnumerable<string> intercepts, int index)
    {
        var n = index.ToString(CultureInfo.InvariantCulture);
        var parameters = method.Parameters.ToList();
        var receiver = method.IsStatic ? string.Empty : "this " + method.ContainingType + " @this";
        var signature = string.Join(", ", (method.IsStatic ? [] : new[] { receiver })
            .Concat(parameters.Select(p => p.Modifier + p.Type + " " + p.Name)));
        var accessorSignature = string.Join(", ", new[] { (method.IsStatic ? method.ContainingType + "? @this" : method.ContainingType + " @this") }
            .Concat(parameters.Select(p => p.Modifier.Replace("params ", string.Empty) + p.Type + " " + p.Name)));
        var arguments = string.Join(", ", new[] { method.IsStatic ? "null" : "@this" }
            .Concat(parameters.Select(p => p.ArgumentModifier + p.Name)));
        var types = string.Join(", ", parameters.Select(p => p.TypeOf));

        sb.AppendLine();
        sb.Append("    private static global::System.Reflection.MethodInfo? __method").Append(n).AppendLine(";");
        sb.AppendLine();
        sb.Append("    private static global::System.Reflection.MethodInfo Method").Append(n).Append(" => __method").Append(n)
            .Append(" ??= typeof(").Append(method.ContainingType.TrimEnd('?')).Append(").GetMethod(\"").Append(method.Name)
            .Append("\", Declared, null, new global::System.Type[] { ").Append(types).Append(" }, null)")
            .Append(" ?? throw new global::System.MissingMethodException(\"").Append(method.Method).AppendLine("\");");
        sb.AppendLine();
        foreach (var attribute in intercepts)
        {
            sb.Append("    ").AppendLine(attribute);
        }

        var awaits = method.Awaits;
        sb.Append("    internal static ").Append(awaits ? "async " : string.Empty).Append(method.ReturnType).Append(' ')
            .Append(method.Name).Append(n).Append('(').Append(signature).AppendLine(")");
        sb.AppendLine("    {");
        if (awaits)
        {
            sb.Append("        await ").Append(Access).Append(".Demand(Method").Append(n).AppendLine(");");
            var returns = method.ReturnType.Contains('<') ? "return await " : "await ";
            sb.Append("        ").Append(returns).Append("Call").Append(n).Append('(').Append(arguments).AppendLine(");");
        }
        else
        {
            sb.Append("        ").Append(Access).Append(".DemandNow(Method").Append(n).AppendLine(");");
            var returns = method.Returns == InterceptedReturn.Void ? string.Empty : "return ";
            sb.Append("        ").Append(returns).Append("Call").Append(n).Append('(').Append(arguments).AppendLine(");");
        }

        sb.AppendLine("    }");
        sb.AppendLine();
        sb.Append("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.")
            .Append(method.IsStatic ? "StaticMethod" : "Method").Append(", Name = \"").Append(method.Name).AppendLine("\")]");
        sb.Append("    private static extern ").Append(method.ReturnType).Append(" Call").Append(n).Append('(').Append(accessorSignature)
            .AppendLine(");");
    }
}
