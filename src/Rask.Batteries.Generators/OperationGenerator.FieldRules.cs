using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;

namespace Rask.Batteries.Generators;

// The rule a field's value object carries, registered for the field (RaskValidation.RegisterFieldRules): asked FIRST, on
// the field's own timing, and a `.Validate(…)` written on the field only for a value it accepted — as on a form over a
// model of the app's own. Left to the dry run alone, a written `.Validate(…)` ran before it and hid it.
public sealed partial class OperationGenerator
{
    private const string ValidateFqn = "global::Rask.Core.Forms.Validate";

    // `RaskValidation.RegisterFieldRules(typeof(DriverCreateInput), static property => property switch { "Name" => …, _ => null });`
    private static void AppendFieldRules(StringBuilder s, string model, IEnumerable<FormField> fields)
    {
        var ruled = fields.Where(static f => f is { ValueObject: not null, Group: null, Rows: null, Attachment: false, Values: false }).ToList();
        if (ruled.Count == 0)
        {
            return;
        }

        s.Append("        ").Append(ValidationFqn).Append(".RegisterFieldRules(typeof(").Append(model).AppendLine("), static property => property switch");
        s.AppendLine("        {");
        foreach (var field in ruled)
        {
            s.Append("            ").Append(SymbolDisplay.FormatLiteral(field.Property, quote: true)).Append(" => ").Append(FieldRule(field)).AppendLine(",");
        }

        s.AppendLine("            _ => null,");
        s.AppendLine("        });");
    }

    // The value object made from the field's value as the entry makes it, its refusal handed back as the field's messages.
    // A field of a Change<T> is empty to keep, so its rule asks only a value typed in.
    private static string FieldRule(FormField field)
    {
        var asked = field with { Optional = field.Optional || field.Change is not null, Change = null };
        var name = SymbolDisplay.FormatLiteral(field.Property, quote: true);
        return "(global::System.Delegate)(" + ValidateFqn + "<" + field.PropertyType + ">)(static __value => { var failures = new " +
               FailureListFqn + "(); _ = " + MadeFrom(asked, "__value", name) +
               "; return global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Select(failures, static __failure => __failure.Message)); })";
    }
}
