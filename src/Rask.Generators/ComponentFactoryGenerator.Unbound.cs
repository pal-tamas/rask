using System;
using System.Linq;
using System.Text;
using Rask.Generators.Shared;

namespace Rask.Generators;

public sealed partial class ComponentFactoryGenerator
{
    // A CONTROL WRITTEN IN A FIELD WITH NO BIND OF ITS OWN: `Ui.Field.Bind(() => r.Price)[MoneyField]`. The field knows the member, so the chain that
    // has not said where its value lives stands there as it is: it converts to a component that is no control yet, and the field gives it the member.
    // Anywhere else nothing will, which the build says (RASK392).
    //
    // Only where the member can be handed on as one type: a control that is generic over exactly what it binds, or over nothing.
    private const string UnboundInterface = " : global::Rask.Core.Forms.IUnboundControl";

    // The type the control binds, or null where a field could not hand it a member.
    private static string? UnboundType(Candidate c)
    {
        if (c.FormControl is not { } control || Openings(c).FirstOrDefault(static o => o.Count == 1 && o[0] is { PropertyName: "Bind", Lift: null }) is null)
        {
            return null;
        }

        if (c.TypeParameters.Length == 0)
        {
            return control.ValueTypeFqn;
        }

        var names = ParseTypeParameters(c.TypeParameters);
        return names.Count == 1 && ConstraintsDeclaredBy(c, c.TypeParameters).Trim().Length == 0 && names.Contains(control.ValueTypeFqn.TrimEnd('?'))
            ? control.ValueTypeFqn
            : null;
    }

    private static void EmitUnbound(StringBuilder sb, Candidate c, string chain, string valueType, string pad)
    {
        const string Member = "global::System.Linq.Expressions.Expression<global::System.Func<TMember>>";
        sb.Append(pad).AppendLine();
        sb.Append(pad).Append("/// <summary>A ").Append(c.TypeName).AppendLine(" that a field gives its member.</summary>");
        sb.Append(pad).Append("public static implicit operator global::Rask.Core.Component(").Append(chain)
            .AppendLine(" control) => global::Rask.Core.Component.RaskUnbound(control);");
        sb.Append(pad).AppendLine();
        sb.Append(pad).Append("global::Rask.Core.Component global::Rask.Core.Forms.IUnboundControl.Over<TMember>(").Append(Member).Append(" bind) => ")
            .AppendLine(c.TypeParameters.Length == 0
                ? "Bind(global::Rask.Core.Forms.ExpressionAccessor.For<TMember, " + valueType + ">(bind, \"" + c.TypeName + "\"));"
                : "Bind(bind);");
    }
}
