using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// What a request's members are made into: per operation, the reader that makes each member into what the entry takes —
// a value object through its rules, every refusal under the member's path — beside what each member's control is told,
// which members must be filled, and the registrations that tell Rask.Core's forms so as the assembly loads.
public sealed partial class OperationGenerator
{
    // The helpers a shape above is written with, once each: a range's end, a value object's lengths its attributes tighten.
    private static void AppendShapeHelpers(StringBuilder s, List<Operation> requested)
    {
        var shapes = requested
            .SelectMany(static o => o.Parameters.Select(static p => HeldField(p)!))
            .SelectMany(static f => (f.Group?.Members ?? f.Rows?.Members ?? new EquatableArray<FormField>([])).Append(f))
            .SelectMany(static f => (f.Group?.Members ?? new EquatableArray<FormField>([])).Append(f))
            .Select(static f => f.Shape)
            .OfType<string>()
            .ToList();
        if (shapes.Exists(static shape => shape.StartsWith(EndOf, StringComparison.Ordinal)))
        {
            AppendEndOf(s);
        }
    }

    private static void AppendRegistrations(StringBuilder s, OperatedAggregate aggregate, List<Operation> requested)
    {
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        // A request's members are bound and its refusals placed by reflection over its public properties, as a model's are.
        foreach (var type in requested.SelectMany(o => NestedModelNames(o).Select(n => RequestName(aggregate, o) + "." + n.Model).Prepend(RequestName(aggregate, o))))
        {
            s.Append("    [global::System.Diagnostics.CodeAnalysis.DynamicDependency(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, typeof(")
                .Append(type).AppendLine("))]");
        }

        s.AppendLine("    internal static void Register()");
        s.AppendLine("    {");
        foreach (var operation in requested)
        {
            AppendRequestRegistrations(s, aggregate, operation);
        }

        s.AppendLine("    }");
        s.AppendLine();
    }

    // A value object of several values that may be absent: nothing in its group is required until one is filled.
    private static void AppendOptionalRegistrations(StringBuilder s, string input, Operation operation)
    {
        var optional = operation.Parameters.Select(static p => HeldField(p)!).Where(static f => f is { Group: not null, Optional: true }).ToList();
        if (optional.Count > 0)
        {
            s.Append("        ").Append(ValidationFqn).Append(".RegisterOptionalFields(typeof(").Append(input).Append("), static property => property is ")
                .Append(string.Join(" or ", optional.Select(static f => SymbolDisplay.FormatLiteral(f.Property, quote: true)))).AppendLine(");");
        }

        foreach (var rows in operation.Parameters.Select(static p => HeldField(p)!.Rows).OfType<FormRows>())
        {
            var optionalGroups = rows.Members.Where(static m => m is { Group: not null, Optional: true }).ToList();
            if (optionalGroups.Count > 0)
            {
                s.Append("        ").Append(ValidationFqn).Append(".RegisterOptionalFields(typeof(").Append(input).Append('.').Append(rows.Model)
                    .Append("), static property => property is ")
                    .Append(string.Join(" or ", optionalGroups.Select(static f => SymbolDisplay.FormatLiteral(f.Property, quote: true)))).AppendLine(");");
            }
        }
    }

    private static void AppendProperty(StringBuilder s, string indent, FormField field, string summary)
    {
        s.Append(indent).Append("/// <summary>").Append(summary).AppendLine("</summary>");
        if (field.Naming is { } naming)
        {
            s.Append(indent).AppendLine(naming);
        }

        s.Append(indent).Append("public ").Append(field.PropertyType).Append(' ').Append(field.Property).Append(" { get; set; }");
        if (field.Default is { } start)
        {
            s.Append(" = ").Append(start).Append(';');
        }
        else if (field.Group is not null)
        {
            s.Append(" = new();");
        }
        else if (field.Rows is not null || field.Values)
        {
            s.Append(" = [];");
        }
        else if (field.Text && !field.PropertyType.EndsWith("?", StringComparison.Ordinal))
        {
            s.Append(" = \"\";");
        }

        s.AppendLine();
        s.AppendLine();
    }

    private static string Outs(Operation operation) =>
        string.Concat(operation.Parameters.Select(static p => ", out var " + Argument(p)));

    // What the generated reader and rules name a parameter's made value (`__p_field`): no name a person writes,
    // so a parameter named `field`, `model`, `input`, `failures` or `operation` shadows none they declare themselves.
    private static string Argument(OperationParameter parameter) => "__p_" + parameter.Name.TrimStart('@');

    // The request's members made into the operation's arguments (`Supply.UpdateRequest`), a number or an id held empty
    // behind its plain member: each value object through its rules, every refusal collected.
    private static void AppendReader(StringBuilder s, OperatedAggregate aggregate, Operation operation, string input)
    {
        s.AppendLine();
        s.Append("    private static bool ").Append(operation.Name).Append("Read(").Append(input).Append(" input, ").Append(FailureListFqn).Append(" failures");
        foreach (var parameter in operation.Parameters)
        {
            s.Append(", out ").Append(FormType(parameter)).Append(' ').Append(Argument(parameter));
        }

        s.AppendLine(")");
        s.AppendLine("    {");
        foreach (var parameter in operation.Parameters)
        {
            var field = HeldField(parameter)!;
            // A gated field is not shown while its gate is shut, so what it holds is not read: kept, or nothing.
            var made = Made(operation, field);
            if (field.Gated)
            {
                var kept = field.Change is { } change ? change + ".Keep" : "default!";
                made = ShutCall(aggregate, field) + " ? " + kept + " : " + made;
            }

            s.Append("        ").Append(Argument(parameter)).Append(" = ").Append(made).AppendLine(";");
        }

        s.AppendLine("        return failures.Count == 0;");
        s.AppendLine("    }");

        foreach (var field in operation.Parameters.Select(static p => HeldField(p)!))
        {
            if (field.Group is not null)
            {
                AppendGroupMade(s, input, operation, field);
            }
            else if (field.Rows is not null)
            {
                AppendRowsMade(s, input, operation, field);
            }
        }
    }

    private static string Made(Operation operation, FormField field)
    {
        var name = SymbolDisplay.FormatLiteral(field.Property, quote: true);
        var given = Held("input", field);
        if (field.Group is not null)
        {
            return operation.Name + field.Property + "Made(" + given + ", " + name + ", failures)" + (field.Optional ? "" : "!");
        }

        if (field.Rows is not null)
        {
            return "[.. " + operation.Name + field.Property + "Made(" + given + ", " + name + ", failures)]";
        }

        return field.Change is { } change ? ChangeMade(field, change) : MadeFrom(field, given, name);
    }

    // A × clicked clears, whatever was typed; an empty field keeps; a value typed in is set, made through its value
    // object's rules.
    private static string ChangeMade(FormField field, string change)
    {
        var given = "input." + field.Property;
        var name = SymbolDisplay.FormatLiteral(field.Property, quote: true);
        var cleared = field.Clearable ? "input." + field.Property + "Cleared ? " + change + ".Clear : " : "";
        var rest = change + ".Keep";
        var value = field.Text ? given + "!" : "__" + field.Property;
        var made = value;
        if (field.ValueObject is { } valueObject)
        {
            made = "global::Rask.Data.GeneratedOperations.Given(() => " + valueObject + ".Create(" + value + ", " + name + "), failures)!";
        }
        else if (field.Attachment)
        {
            made = AttachmentOf(value, name);
        }

        var filled = field.Text ? "!string.IsNullOrWhiteSpace(" + given + ")" : given + " is { } __" + field.Property;
        return cleared + "(" + filled + " ? " + change + ".Set(" + made + ") : " + rest + ")";
    }

    // Per model — the request's own, and each group's and each row's — what each member's control is told and which must be filled.
    private static void AppendShapesAndRequired(StringBuilder s, Operation operation)
    {
        var fields = operation.Parameters.Select(static p => HeldField(p)!).ToList();
        AppendShapesAndRequired(s, operation.Name, fields);
        foreach (var field in fields)
        {
            if ((field.Group?.Members ?? field.Rows?.Members) is { } members)
            {
                AppendShapesAndRequired(s, operation.Name + field.Property, [.. members]);
            }

            foreach (var (key, member) in RowGroups(operation.Name, field))
            {
                AppendShapesAndRequired(s, key, [.. member.Group!.Members]);
            }
        }
    }

    private static void AppendShapesAndRequired(StringBuilder s, string key, List<FormField> fields)
    {
        s.AppendLine();
        s.Append("    private static ").Append(FieldShapeFqn).Append("? ").Append(key).AppendLine("ShapeOf(string property) =>");
        s.AppendLine("        property switch");
        s.AppendLine("        {");
        foreach (var field in fields.Where(static f => f.Shape is not null))
        {
            s.Append("            ").Append(SymbolDisplay.FormatLiteral(field.Property, quote: true)).Append(" => ").Append(field.Shape).AppendLine(",");
        }

        s.AppendLine("            _ => null,");
        s.AppendLine("        };");
        s.AppendLine();
        s.Append("    private static bool ").Append(key).AppendLine("Required(string property) =>");
        var required = fields.Where(static f => f.Required).Select(static f => SymbolDisplay.FormatLiteral(f.Property, quote: true)).ToList();
        s.Append("        ").Append(required.Count == 0 ? "false" : "property is " + string.Join(" or ", required)).AppendLine(";");
    }
}
