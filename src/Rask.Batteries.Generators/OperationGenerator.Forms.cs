using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// F-43: a form straight over an operation — `Form.For(Supply.Change, id)[f => [ … ]]` — whose fields are the operation's
// parameters. Per operation: a model (`SupplyChangeInput`, a property per parameter, a value object of one value held
// as that value), its field shapes and required fields, the operation's dry run as the store's rules a form asks as
// each field is committed, and the `Form.For` overload that fills it from the aggregate and saves it through the entry.
public sealed partial class OperationGenerator
{
    private const string OperationFormType = "Rask.Core.Forms.OperationForm`1";
    private const string OperationFormFqn = "global::Rask.Core.Forms.OperationForm";
    private const string FailureFqn = "global::Rask.Wire.FieldFailure";
    private const string FailureListFqn = "global::System.Collections.Generic.List<global::Rask.Wire.FieldFailure>";
    private const string TokenFqn = "global::System.Threading.CancellationToken";
    private const string ValidationFqn = "global::Rask.Core.Forms.RaskValidation";
    private const string HiddenFqn = "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]";

    // The most a Func takes; an entry that takes more is given as a delegate of its own the form declares (`ChangeEntry`).
    private const int MostFuncParameters = 16;

    // What a marked entry's hidden overload names its mark: no operation's parameter, as `__` starts none a person writes.
    private const string MarkParameter = "__mark";

    internal static readonly DiagnosticDescriptor Rask188 = new(
        "RASK188",
        "An operation gets no Form.For, as one of its parameters is no field a form holds",
        "'{0}.{1}' gets no 'Form.For({0}.{1}, …)': {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        true,
        description: "Form.For(Supply.Change, id) is a form whose fields are the operation's parameters: a value (text, "
                     + "number, day, bool, enum, id), a value object of one value, a value object of several values, a list "
                     + "of rows. An operation that takes anything else gets no form, and this says which parameter keeps it "
                     + "from one.",
        helpLinkUri: DiagnosticHelp.Link("RASK188"));

    /// <summary>One parameter as a field of the operation's form, or null for a type no form field holds.</summary>
    /// <param name="Property">The field's name: the parameter's, capitalised, as the aggregate names what it sets.</param>
    /// <param name="PropertyType">What the field holds: the parameter's own type, or a value object's one value.</param>
    /// <param name="ValueObject">The value object the field is made into, or null for a value taken as it is.</param>
    /// <param name="Optional">Whether the parameter may be null.</param>
    /// <param name="Required">Whether the field must be filled.</param>
    /// <param name="Text">Whether the value object holds a text.</param>
    /// <param name="Fill">What the aggregate holds for it, read off <c>aggregate</c>, or null when it names nothing alike.</param>
    private sealed record FormField(
        string Property, string PropertyType, string? ValueObject, bool Optional, bool Required, bool Text, string? Fill)
    {
        /// <summary>The <c>Change&lt;T&gt;</c> the parameter is, or null for a value taken as it is.</summary>
        public string? Change { get; init; }

        /// <summary>Whether its value may be taken away: a "Clear" beside the field (<c>{Property}Cleared</c>).</summary>
        public bool Clearable { get; init; }

        /// <summary>The C# of what a control bound to it is told (<c>DriverName.__Field</c>), or null for nothing.</summary>
        public string? Shape { get; init; }

        /// <summary>Whether a value type is held as its nullable twin, and so refused as required when left empty.</summary>
        public bool Lifted { get; init; }

        /// <summary>The C# a field nothing fills starts from: the parameter's declared default, or null for none.</summary>
        public string? Default { get; init; }

        /// <summary>The fields of a value object of several values, or null for a field of one value.</summary>
        public FormGroup? Group { get; init; }

        /// <summary>The rows of a list, or null for a field of one value.</summary>
        public FormRows? Rows { get; init; }

        /// <summary>Whether it is a <c>Rask.Storage.Attachment</c>: a file picked into the field, stored with the row.</summary>
        public bool Attachment { get; init; }

        /// <summary>Whether the aggregate gates the member it writes (<c>b.Gated</c>): hidden, and unread, while shut.</summary>
        public bool Gated { get; init; }

        /// <summary>Whether it holds a list of plain values — the ids of links — handed on as it is.</summary>
        public bool Values { get; init; }

        /// <summary>
        ///     The <c>[Display]</c> the field's property carries, written out — the parameter's, else the aggregate
        ///     property's it writes — so its label, its help and every message about it say what the domain named it.
        /// </summary>
        public string? Naming { get; init; }
    }

    private static FormField? FieldOf(EntryValue value, INamedTypeSymbol aggregate)
    {
        var input = InputName(aggregate.Name, value.Operation);
        FormField? field;
        if (value.Ids is { } ids)
        {
            field = IdsFieldOf(value, ids);
        }
        else if (value.Rows is not null)
        {
            field = RowsFieldOf(value, aggregate, input);
        }
        else
        {
            field = ParameterFieldOf(value, aggregate) ?? GroupFieldOf(value, aggregate, input) ?? RowsFieldOf(value, aggregate, input);
        }

        if (field is not null && DisplayedBy(value, aggregate) is { } display)
        {
            field = field with { Naming = ValidationAttributeSource.Written(display) };
        }

        return field is { Rows: null } && GatedNames(aggregate).Contains(field.Property) ? field with { Gated = true } : field;
    }

    // The [Display] a value is named by: its own — the parameter's, or the property a default entry is made from — else
    // that of the aggregate's property of its name, which the entry writes (`VehicleId vehicle` → `Vehicle`).
    private static AttributeData? DisplayedBy(EntryValue value, INamedTypeSymbol aggregate) =>
        ValidationAttributeSource.DisplayOf(value.Annotated)
        ?? ValidationAttributeSource.DisplayOf(PropertyNamed(aggregate, Capitalised(value.Name)));

    // A list of links as the ids each names: a field that holds a list of ids (a multiple select), filled from the links.
    private static FormField IdsFieldOf(EntryValue value, IdList ids) =>
        new(Capitalised(value.Name), "global::System.Collections.Generic.List<" + ids.Element + ">", null, Optional: false, Required: false, Text: false, ids.Fill)
        {
            Values = true,
        };

    // The members the aggregate's static Configure gates — `b.Gated(x => x.Card, Module.Tachograph)` — read as written.
    private static HashSet<string> GatedNames(INamedTypeSymbol aggregate)
    {
        var gated = new HashSet<string>(StringComparer.Ordinal);
        foreach (var syntax in aggregate.GetMembers("Configure").OfType<IMethodSymbol>()
                     .Where(static m => m.IsStatic)
                     .SelectMany(static m => m.DeclaringSyntaxReferences)
                     .Select(static r => r.GetSyntax()))
        {
            foreach (var call in syntax.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax>())
            {
                if (call is
                    {
                        Expression: Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Gated" },
                        ArgumentList.Arguments.Count: > 0,
                    } &&
                    call.ArgumentList.Arguments[0].Expression is Microsoft.CodeAnalysis.CSharp.Syntax.LambdaExpressionSyntax
                    {
                        Body: Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax member,
                    })
                {
                    gated.Add(member.Name.Identifier.ValueText);
                }
            }
        }

        return gated;
    }

    // `GeneratedGates.IsShut(typeof(Driver), "Card")`: whether the member a gated field writes is shut for the work in flight.
    private static string ShutCall(OperatedAggregate aggregate, FormField field) =>
        "global::Rask.Data.GeneratedGates.IsShut(typeof(" + aggregate.FullyQualifiedName + "), " + SymbolDisplay.FormatLiteral(field.Property, quote: true) + ")";

    private static FormField? ParameterFieldOf(EntryValue parameter, INamedTypeSymbol aggregate)
    {
        // Change<T>: an empty field keeps the value, so nothing is read into it; a nullable T may be cleared too.
        if (parameter.Type is INamedTypeSymbol { Name: "Change", TypeArguments.Length: 1, ContainingNamespace: { Name: "Values", ContainingNamespace.Name: "Rask" } } change)
        {
            var held = change.TypeArguments[0];
            var clearable = held.NullableAnnotation == NullableAnnotation.Annotated ||
                            held.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
            var bare = held is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
                ? nullable.TypeArguments[0]
                : held.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
            return ValueFieldOf(parameter, bare, aggregate) is { } field
                ? field with
                {
                    PropertyType = Optionally(field.PropertyType),
                    Optional = true,
                    Required = false,
                    Lifted = false,
                    Fill = null,
                    Change = change.ToDisplayString(TypeFormat),
                    Clearable = clearable,
                }
                : null;
        }

        return ValueFieldOf(parameter, parameter.Type, aggregate);
    }

    private const string UploadFqn = "global::Rask.Values.Upload";

    private const string AttachmentFqn = "global::Rask.Storage.Attachment";

    // The picked file handed on as a save the row stores, a refusal of the store told under `name`.
    private static string AttachmentOf(string picked, string name) =>
        AttachmentFqn + ".Of(global::Rask.Storage.Files.Save(" + picked + ".OpenRead(), " + picked + ".Name), " + name + ")";

    private static bool IsAttachment(ITypeSymbol type) =>
        type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) is INamedTypeSymbol { Name: "Attachment", Arity: 0, ContainingType: null } named &&
        string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Storage", StringComparison.Ordinal);

    private static string Optionally(string type) => type.EndsWith("?", StringComparison.Ordinal) ? type : type + "?";

    private static FormField? ValueFieldOf(EntryValue parameter, ITypeSymbol parameterType, INamedTypeSymbol aggregate)
    {
        var property = Capitalised(parameter.Name);
        var optional = parameter.Optional || parameterType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
        // A file: the field holds what the reader picked, and the operation is given it as an attachment to store.
        if (IsAttachment(parameterType))
        {
            return new FormField(property, UploadFqn + "?", null, optional, Required: !optional, Text: false, Fill: null) { Attachment = true };
        }

        var held = aggregate.GetMembers(property).OfType<IPropertySymbol>().FirstOrDefault(static p => !p.IsStatic);
        // A declared default (`int count = 3`) is what the field starts from where nothing is read into it; a null one is empty.
        var field = MemberField(property, parameterType, optional, held, "aggregate", lift: true);
        // What the parameter's own attributes say of its field: `[DataType(DataType.Date)] WallMoment? at` is a day.
        if (field is not null)
        {
            var value = parameterType is INamedTypeSymbol named && OneValueOf(named) is { } inner ? inner : parameterType;
            field = field with { Shape = FieldShapeHints.Annotated(parameter.Annotated, value, field.Shape) };
        }

        return field is { ValueObject: null } && parameter.StartsFrom is { } start ? field with { Default = start } : field;
    }

    // The one value a value object holds: the positional parameter of one declared from Text, Number, Integer, Day,
    // Moment or FileValue (its Upload), or of a one-member `record TankSize(int Value) : Value` — whose value is one a field holds as it is.
    private static ITypeSymbol? OneValueOf(INamedTypeSymbol type) =>
        AggregateShape.SecretKindOf(type) is not null
            ? TextOf(type)
            : AggregateShape.DeclaredValueBaseOf(type) switch
            {
                "Text" or "Number" or "Integer" or "Day" or "Moment" or "FileValue" => PositionalValueOf(type),
                "Value" when AggregateShape.HoldsOneValue(type) && PositionalValueOf(type) is { } held && IsFormValue(held) => held,
                _ => null,
            };

    // A secret is typed as text: the string its base is made from (its own generated constructor, which another
    // generator writes, is not seen here).
    private static ITypeSymbol? TextOf(INamedTypeSymbol type) =>
        type.BaseType?.InstanceConstructors
            .SelectMany(static c => c.Parameters)
            .Select(static p => p.Type)
            .FirstOrDefault(static t => t.SpecialType == SpecialType.System_String);

    private static ITypeSymbol? PositionalValueOf(INamedTypeSymbol type) =>
        type.InstanceConstructors
            .Where(c => c.Parameters.Length == 1 && !SymbolEqualityComparer.Default.Equals(c.Parameters[0].Type, type))
            .Select(static c => c.Parameters[0].Type)
            .FirstOrDefault();

    // Only the bases a control is drawn for declare what it is told (`__Field`); a `: Value` one declares nothing.
    private static bool DeclaresShape(INamedTypeSymbol type) =>
        AggregateShape.DeclaredValueBaseOf(type) is "Text" or "Number" or "Integer" or "Day" or "Moment" or "FileValue" ||
        AggregateShape.SecretKindOf(type) is not null;

    // A value a field holds as it is: text, a number, a day, a bool, an enum, an id — any value type, and a string.
    private static bool IsFormValue(ITypeSymbol type) =>
        type.SpecialType == SpecialType.System_String || type.IsValueType || type.TypeKind == TypeKind.Error;

    private static string Capitalised(string name) =>
        name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name.Substring(1);

    // The entry a form calls, as the delegate a method group of it converts to — and what tells two operations apart.
    private static string? EntryDelegate(OperatedAggregate aggregate, Operation operation) =>
        FormEntryParameters(aggregate, operation) is { } parameters
            ? "global::System.Func<" + string.Join(", ", parameters.Select(static p => p.Type).Append(EntryResult(aggregate, operation))) + ">"
            : null;

    // What the entry takes, in order — the id and version an operation is told, its parameters, the token — or null when
    // a parameter is no field a form holds.
    private static List<(string Type, string Name)>? FormEntryParameters(OperatedAggregate aggregate, Operation operation)
    {
        if (operation.Parameters.Any(static p => p.Field is null))
        {
            return null;
        }

        var parameters = new List<(string Type, string Name)>();
        if (!operation.Factory)
        {
            parameters.Add((aggregate.IdType, "id"));
            if (aggregate.Versioned)
            {
                parameters.Add(("int", "version"));
            }
        }

        parameters.AddRange(operation.Parameters.Select(static p => (p.Type, p.Name)));
        parameters.Add((TokenFqn, "cancellationToken"));
        return parameters;
    }

    private static string EntryResult(OperatedAggregate aggregate, Operation operation) =>
        operation.Factory ? TaskFqn + "<" + aggregate.FullyQualifiedName + ">" : TaskFqn;

    // Whether the form takes its entry as `{Operation}Entry`, a delegate it declares: one past a Func's sixteen, or one
    // whose signature another operation shares, told apart by the mark its hidden overload takes first.
    private static bool EntryDeclared(OperatedAggregate aggregate, Operation operation, bool marked) =>
        marked || FormEntryParameters(aggregate, operation) is { Count: > MostFuncParameters };

    // What the declared entry takes: the mark first when the operation is told apart by one, then the entry's own.
    private static List<(string Type, string Name)> DeclaredEntryParameters(OperatedAggregate aggregate, Operation operation, bool marked)
    {
        var parameters = FormEntryParameters(aggregate, operation)!;
        if (marked)
        {
            parameters.Insert(0, (MarkName(aggregate, operation), MarkParameter));
        }

        return parameters;
    }

    // `public delegate Task ChangeEntry(Guid id, int version, …, CancellationToken cancellationToken);`: the entry of an
    // operation past Func's sixteen, which its method group converts to just as it would to a Func — or, with the mark
    // first, the one overload of an entry whose signature another shares that its method group alone converts to.
    private static void AppendEntryDelegate(StringBuilder s, OperatedAggregate aggregate, Operation operation, bool marked)
    {
        var parameters = DeclaredEntryParameters(aggregate, operation, marked);
        s.Append("    /// <summary>The entry <c>").Append(aggregate.Name).Append('.').Append(operation.Name)
            .Append(marked ? "</c>, marked as its own, since another entry takes the same parameters" : "</c>, which takes more than a Func holds")
            .AppendLine(": what its method group converts to in <c>Form.For</c>.</summary>");
        foreach (var (_, name) in parameters)
        {
            var bare = name.TrimStart('@');
            s.Append("    /// <param name=\"").Append(bare).Append("\">What the entry is given as <c>").Append(bare).AppendLine("</c>.</param>");
        }

        s.AppendLine("    /// <returns>The write, done.</returns>");
        s.Append("    ").AppendLine(HiddenFqn);
        s.Append("    public delegate ").Append(EntryResult(aggregate, operation)).Append(' ').Append(operation.Name).Append("Entry(")
            .Append(string.Join(", ", parameters.Select(static p => p.Type + " " + p.Name))).AppendLine(");");
        s.AppendLine();
    }

    private static Dictionary<string, int> SignatureCounts(IEnumerable<OperatedAggregate> all)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var aggregate in all.Where(static a => a.Forms))
        {
            foreach (var operation in aggregate.Operations)
            {
                if (EntryDelegate(aggregate, operation) is { } entry)
                {
                    counts[entry] = counts.TryGetValue(entry, out var count) ? count + 1 : 1;
                }
            }
        }

        return counts;
    }

    private static string? RenderForms(OperatedAggregate aggregate, Dictionary<string, int> signatures, List<Unformed> unformed)
    {
        var formed = Formed(aggregate, signatures, unformed);
        var deleting = aggregate.Dialog && aggregate.Delete is not null;
        if (formed.Count == 0 && !deleting)
        {
            return null;
        }

        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        if (aggregate.Namespace is { } ns)
        {
            s.Append("namespace ").Append(ns).AppendLine(";");
        }

        s.AppendLine();
        foreach (var (operation, _) in formed)
        {
            AppendInput(s, aggregate, operation);
        }

        var forms = aggregate.Name + "OperationForms";
        s.Append("/// <summary>The forms over the operations of <c>").Append(aggregate.Name).AppendLine("</c>: <c>Form.For(…)</c>.</summary>");
        s.AppendLine(HiddenFqn);
        s.Append(aggregate.Accessibility).Append(" static class ").AppendLine(forms);
        s.AppendLine("{");
        if (formed.Count > 0)
        {
            AppendRegistrations(s, aggregate, formed);
        }

        if (deleting)
        {
            AppendDialogDelete(s, aggregate);
        }

        // A classic extension of the seed, which the chain analyzer knows as an opening that takes the owed steps itself.
        foreach (var (operation, marked) in formed)
        {
            AppendFor(s, aggregate, operation, marked);
        }

        foreach (var (operation, _) in formed)
        {
            AppendLoader(s, aggregate, operation);
            AppendReader(s, aggregate, operation);
            AppendShapesAndRequired(s, operation);
            AppendRules(s, aggregate, operation);
        }

        AppendShapeHelpers(s, formed);
        AppendMarkedEntries(s, aggregate, formed);
        s.AppendLine("}");
        return s.ToString();
    }

    // The operations a form is made for: every parameter one a field holds. One whose entry takes what another's takes is
    // marked, so `Form.For(Product.Archive, id)` and `Form.For(Product.Restore, id)` still pick one each.
    private static List<(Operation Operation, bool Marked)> Formed(
        OperatedAggregate aggregate, Dictionary<string, int> signatures, List<Unformed> unformed)
    {
        var formed = new List<(Operation Operation, bool Marked)>();
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var operation in aggregate.Operations)
        {
            // Overloads share a form's names (its input, its rules): the first declared has it, a later one says so.
            if (named.Contains(operation.Name))
            {
                unformed.Add(new Unformed(aggregate.Name, operation.Name,
                    "an earlier overload of '" + operation.Name + "' has the form — Form.For takes the first declared; call this one by its entry",
                    operation.Location));
                continue;
            }

            if (EntryDelegate(aggregate, operation) is not { } entry)
            {
                unformed.Add(new Unformed(aggregate.Name, operation.Name, WhyUnformed(operation), operation.Location));
                continue;
            }

            named.Add(operation.Name);
            formed.Add((operation, signatures[entry] > 1));
        }

        return formed;
    }

    // `ProductOperationForms.ArchiveMark`: the type only Archive's hidden overload takes, which tells its method group apart.
    private static string MarkName(OperatedAggregate aggregate, Operation operation) =>
        aggregate.Name + "OperationForms." + operation.Name + "Mark";

    // `public readonly struct ArchiveMark { }`, in the forms class: what only Archive's hidden overload takes first.
    private static void AppendMark(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        s.Append("    /// <summary>Tells <c>").Append(aggregate.Name).Append('.').Append(operation.Name)
            .AppendLine("</c> apart from an entry that takes the same parameters: what its hidden overload takes first.</summary>");
        s.Append("    ").AppendLine(HiddenFqn);
        s.Append("    public readonly struct ").Append(operation.Name).AppendLine("Mark { }");
        s.AppendLine();
    }

    // The hidden overload of each marked entry, taking its mark first: the one overload its method group has that
    // converts to the delegate its `Form.For` takes, and no other operation's does.
    private static void AppendMarkedEntries(StringBuilder s, OperatedAggregate aggregate, List<(Operation Operation, bool Marked)> formed)
    {
        var marked = formed.Where(static f => f.Marked).Select(static f => f.Operation).ToList();
        if (marked.Count == 0)
        {
            return;
        }

        s.AppendLine();
        s.Append("    extension(").Append(aggregate.FullyQualifiedName).AppendLine(")");
        s.AppendLine("    {");
        foreach (var operation in marked)
        {
            var parameters = DeclaredEntryParameters(aggregate, operation, marked: true);
            s.Append("        /// <summary>Runs <c>").Append(operation.Name).Append("</c> as its entry does: what <c>Form.For(")
                .Append(aggregate.Name).Append('.').Append(operation.Name).AppendLine(", …)</c> converts it to.</summary>");
            foreach (var (_, name) in parameters)
            {
                var bare = name.TrimStart('@');
                s.Append("        /// <param name=\"").Append(bare).Append("\">What the entry is given as <c>").Append(bare).AppendLine("</c>.</param>");
            }

            s.AppendLine("        /// <returns>The write, done.</returns>");
            s.Append("        ").AppendLine(HiddenFqn);
            s.Append("        public static ").Append(EntryResult(aggregate, operation)).Append(' ').Append(operation.Name).Append('(')
                .Append(string.Join(", ", parameters.Select(static p => p.Type + " " + p.Name))).AppendLine(") =>");
            s.Append("            ").Append(aggregate.FullyQualifiedName).Append('.').Append(operation.Name).Append('(')
                .Append(string.Join(", ", parameters.Skip(1).Select(static p => p.Name))).AppendLine(");");
            s.AppendLine();
        }

        s.AppendLine("    }");
    }

    // What keeps an operation from a form, for RASK188: the first parameter no field holds.
    private static string WhyUnformed(Operation operation)
    {
        var parameter = operation.Parameters.First(static p => p.Field is null);
        return "its parameter '" + parameter.Name.TrimStart('@') + "' (" + parameter.Type.Replace("global::", "") +
               ") is no value, value object or list of rows a field holds — take a value object of it, or a value";
    }

    /// <summary>An operation no <c>Form.For</c> is generated for, and why (RASK188).</summary>
    private sealed record Unformed(string Aggregate, string Operation, string Why, SymbolLocation? Location);

    // The helpers a shape above is written with, once each: a range's end, a value object's lengths its attributes tighten.
    private static void AppendShapeHelpers(StringBuilder s, List<(Operation Operation, bool Marked)> formed)
    {
        var shapes = formed
            .SelectMany(static f => f.Operation.Parameters.Select(static p => p.Field!))
            .SelectMany(static f => (f.Group?.Members ?? f.Rows?.Members ?? new EquatableArray<FormField>([])).Append(f))
            .SelectMany(static f => (f.Group?.Members ?? new EquatableArray<FormField>([])).Append(f))
            .Select(static f => f.Shape)
            .OfType<string>()
            .ToList();
        if (shapes.Exists(static shape => shape.StartsWith(EndOf, StringComparison.Ordinal)))
        {
            AppendEndOf(s);
        }

        if (FieldShapeHints.UseWithin(shapes))
        {
            FieldShapeHints.AppendWithin(s);
        }
    }

    private static void AppendRegistrations(StringBuilder s, OperatedAggregate aggregate, List<(Operation Operation, bool Marked)> formed)
    {
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        foreach (var (_, type) in formed.SelectMany(f => NestedModels(aggregate, f.Operation)))
        {
            s.Append("    [global::System.Diagnostics.CodeAnalysis.DynamicDependency(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, typeof(")
                .Append(type).AppendLine("))]");
        }

        s.AppendLine("    internal static void Register()");
        s.AppendLine("    {");
        foreach (var (operation, _) in formed)
        {
            var input = InputName(aggregate, operation);
            s.Append("        ").Append(ValidationFqn).Append(".RegisterFieldShapes(typeof(").Append(input).Append("), ").Append(operation.Name).AppendLine("ShapeOf);");
            s.Append("        ").Append(ValidationFqn).Append(".RegisterRequiredFields(typeof(").Append(input).Append("), ").Append(operation.Name).AppendLine("Required);");
            foreach (var (key, type) in NestedModels(aggregate, operation))
            {
                s.Append("        ").Append(ValidationFqn).Append(".RegisterFieldShapes(typeof(").Append(type).Append("), ").Append(key).AppendLine("ShapeOf);");
                s.Append("        ").Append(ValidationFqn).Append(".RegisterRequiredFields(typeof(").Append(type).Append("), ").Append(key).AppendLine("Required);");
            }

            // A value object of several values that may be absent: nothing in its group is required until one is filled.
            var optional = operation.Parameters.Select(static p => p.Field!).Where(static f => f is { Group: not null, Optional: true }).ToList();
            if (optional.Count > 0)
            {
                s.Append("        ").Append(ValidationFqn).Append(".RegisterOptionalFields(typeof(").Append(input).Append("), static property => property is ")
                    .Append(string.Join(" or ", optional.Select(static f => SymbolDisplay.FormatLiteral(f.Property, quote: true)))).AppendLine(");");
            }

            foreach (var rows in operation.Parameters.Select(static p => p.Field!.Rows).OfType<FormRows>())
            {
                var optionalGroups = rows.Members.Where(static m => m is { Group: not null, Optional: true }).ToList();
                if (optionalGroups.Count > 0)
                {
                    s.Append("        ").Append(ValidationFqn).Append(".RegisterOptionalFields(typeof(").Append(input).Append('.').Append(rows.Model)
                        .Append("), static property => property is ")
                        .Append(string.Join(" or ", optionalGroups.Select(static f => SymbolDisplay.FormatLiteral(f.Property, quote: true)))).AppendLine(");");
                }
            }

            var gated = operation.Parameters.Select(static p => p.Field!).Where(static f => f.Gated).ToList();
            if (gated.Count > 0)
            {
                s.Append("        ").Append(ValidationFqn).Append(".RegisterHiddenFields(typeof(").Append(input).Append("), static property => property switch { ")
                    .Append(string.Join(", ", gated.Select(f => SymbolDisplay.FormatLiteral(f.Property, quote: true) + " => " + ShutCall(aggregate, f))))
                    .AppendLine(", _ => false });");
            }

            s.Append("        ").Append(ValidationFqn).Append(".RegisterStoreRules(typeof(").Append(input).Append("), static _ => new ").Append(operation.Name).AppendLine("Rules());");
            var clearable = operation.Parameters.Select(static p => p.Field!).Where(static f => f.Clearable).ToList();
            if (clearable.Count > 0)
            {
                s.Append("        ").Append(ValidationFqn).Append(".RegisterClearing(typeof(").Append(input).Append("), static property => property switch { ")
                    .Append(string.Join(", ", clearable.Select(static f => SymbolDisplay.FormatLiteral(f.Property, quote: true) + " => " + SymbolDisplay.FormatLiteral(f.Property + "Cleared", quote: true))))
                    .AppendLine(", _ => null });");
            }
        }

        s.AppendLine("    }");
        s.AppendLine();
    }

    // `Ui.EditorDialog.In("edit")[…].Delete(Driver.Delete)`: the dialog's Delete button, over the record its key names —
    // tried as it is stored now (a record deleted meanwhile says it is gone), then deleted at the version stored now.
    private static void AppendDialogDelete(StringBuilder s, OperatedAggregate aggregate)
    {
        var entry = "global::System.Func<" + aggregate.IdType + ", " + (aggregate.Versioned ? "int, " : "") + TokenFqn + ", " + TaskFqn + ">";
        var parse = string.Equals(aggregate.IdType, "string", StringComparison.Ordinal)
            ? "editing is { } id"
            : aggregate.IdType.TrimEnd('?') + ".TryParse(editing, out var id)";
        var version = aggregate.Versioned ? "aggregate.Version, " : "";

        s.Append("    /// <summary>A Delete button in the dialog for the <c>").Append(aggregate.Name)
            .AppendLine("</c> its key names: tried first, asked, then deleted through the entry.</summary>");
        s.AppendLine("    /// <param name=\"dialog\">The editor dialog.</param>");
        s.Append("    /// <param name=\"delete\">The delete: <c>").Append(aggregate.Name).AppendLine(".Delete</c>.</param>");
        s.AppendLine("    /// <returns>The same dialog.</returns>");
        s.Append("    public static global::Rask.UiEditorDialog Delete(this global::Rask.UiEditorDialog dialog, ").Append(entry).AppendLine(" delete)");
        s.AppendLine("    {");
        s.AppendLine("        dialog.Deleting(");
        s.Append("            async (editing, cancellationToken) => ").Append(parse)
            .Append(" ? await global::Rask.Data.GeneratedOperations.TryRemoveAsStored<").Append(aggregate.FullyQualifiedName)
            .AppendLine(">(id!, cancellationToken).ConfigureAwait(false) : global::System.Array.Empty<" + FailureFqn + ">(),");
        s.AppendLine("            async (editing, cancellationToken) =>");
        s.AppendLine("            {");
        s.Append("                if (").Append(parse).AppendLine(")");
        s.AppendLine("                {");
        if (aggregate.Versioned)
        {
            s.Append("                    var aggregate = await global::Rask.Data.GeneratedOperations.Stored<").Append(aggregate.FullyQualifiedName)
                .AppendLine(">(id!, cancellationToken).ConfigureAwait(false);");
        }

        s.Append("                    await delete(id, ").Append(version).AppendLine("cancellationToken).ConfigureAwait(false);");
        s.AppendLine("                }");
        s.AppendLine("            },");
        s.Append("            static () => global::Rask.Data.GeneratedOperations.Admits(").Append(RuleReference(aggregate, aggregate.Delete?.Rule)).AppendLine("));");
        s.AppendLine("        return dialog;");
        s.AppendLine("    }");
        s.AppendLine();
    }

    private static string InputName(OperatedAggregate aggregate, Operation operation) => InputName(aggregate.Name, operation.Name);

    private static string InputName(string aggregate, string operation) => aggregate + operation + "Input";

    private static void AppendInput(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var input = InputName(aggregate, operation);
        s.Append("/// <summary>The fields of a form over <c>").Append(aggregate.Name).Append('.').Append(operation.Name)
            .AppendLine("(…)</c>: one per parameter.</summary>");
        s.AppendLine(HiddenFqn);
        s.Append(aggregate.Accessibility).Append(" sealed class ").AppendLine(input);
        s.AppendLine("{");
        if (!operation.Factory)
        {
            s.AppendLine("    /// <summary>Starts the fields of the aggregate with <paramref name=\"id\" />, read at <paramref name=\"version\" />.</summary>");
            s.AppendLine("    /// <param name=\"id\">The aggregate the form changes.</param>");
            s.AppendLine("    /// <param name=\"version\">The version it was read at.</param>");
            s.Append("    public ").Append(input).Append('(').Append(aggregate.IdType).AppendLine(" id, int version) => (Id, Version) = (id, version);");
            s.AppendLine();
            s.AppendLine("    /// <summary>The aggregate the form changes: never a field.</summary>");
            s.Append("    public ").Append(aggregate.IdType).AppendLine(" Id { get; }");
            s.AppendLine();
            s.AppendLine("    /// <summary>The version the aggregate was read at: never a field.</summary>");
            s.AppendLine("    public int Version { get; }");
            s.AppendLine();
            AppendOf(s, aggregate, operation);
        }

        foreach (var parameter in operation.Parameters)
        {
            var field = parameter.Field!;
            AppendProperty(s, "    ", field, "What <c>" + operation.Name + "</c> is given as <c>" + parameter.Name.TrimStart('@') + "</c>.");
            if (field.Clearable)
            {
                s.Append("    /// <summary>Whether <c>").Append(field.Property).AppendLine("</c> is to be cleared rather than kept: the Clear beside its field.</summary>");
                s.Append("    public bool ").Append(field.Property).AppendLine("Cleared { get; set; }");
                s.AppendLine();
            }
        }

        foreach (var field in operation.Parameters.Select(static p => p.Field!))
        {
            if (field.Group is { } group)
            {
                AppendNested(s, group.Model, "The fields of <c>" + field.Property + "</c>: one per member of the value object.", group.Members);
            }
            else if (field.Rows is { } rows)
            {
                AppendNested(s, rows.Model, "One row of <c>" + field.Property + "</c>: add one with <c>" + field.Property + ".Add(new())</c>.", rows.Members);
                foreach (var (_, member) in RowGroups(operation.Name, field))
                {
                    AppendNested(s, member.Group!.Model, "The fields of a row's <c>" + member.Property + "</c>: one per member of the value object.", member.Group.Members);
                }
            }
        }

        s.AppendLine("}");
        s.AppendLine();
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

    private static void AppendNested(StringBuilder s, string model, string summary, EquatableArray<FormField> members)
    {
        s.Append("    /// <summary>").Append(summary).AppendLine("</summary>");
        s.Append("    public sealed class ").AppendLine(model);
        s.AppendLine("    {");
        foreach (var member in members)
        {
            AppendProperty(s, "        ", member, "Its <c>" + member.Property + "</c>.");
        }

        s.AppendLine("    }");
        s.AppendLine();
    }

    private static void AppendFor(StringBuilder s, OperatedAggregate aggregate, Operation operation, bool marked)
    {
        var input = InputName(aggregate, operation);
        var form = OperationFormFqn + "<" + input + ">";
        var entry = EntryDelegate(aggregate, operation)!;
        if (EntryDeclared(aggregate, operation, marked))
        {
            if (marked)
            {
                AppendMark(s, aggregate, operation);
            }

            AppendEntryDelegate(s, aggregate, operation, marked);
            entry = operation.Name + "Entry";
        }

        s.Append("        /// <summary>A form over <c>").Append(aggregate.Name).Append('.').Append(operation.Name)
            .AppendLine("(…)</c>, whose fields are its parameters: filled from what is stored, checked as it is filled in, saved through the entry.</summary>");
        s.AppendLine("        /// <param name=\"operation\">The operation: <c>" + aggregate.Name + "." + operation.Name + "</c>.</param>");
        if (!operation.Factory)
        {
            s.AppendLine("        /// <param name=\"id\">The aggregate it changes.</param>");
        }

        s.AppendLine("        /// <returns>The form; its fields go in its indexer.</returns>");
        s.AppendLine("        /// <param name=\"form\">The form seed: <c>Form</c>.</param>");
        s.Append("        public static ").Append(form).Append(" For(this global::Rask.Core.RaskSeed_Form form, ").Append(entry).Append(" operation");
        if (!operation.Factory)
        {
            s.Append(", ").Append(aggregate.IdType).Append(" id");
        }

        s.AppendLine(") =>");
        s.Append("            global::Rask.Core.Forms.OperationForms.Of<").Append(input).AppendLine(">(");
        s.Append("                ").Append(operation.Factory ? "null" : "id").AppendLine(",");
        AppendLoad(s, operation, input);
        AppendSubmit(s, aggregate, operation, marked);
        s.Append("                static () => global::Rask.Data.GeneratedOperations.Admits(").Append(RuleReference(aggregate, operation.Rule)).AppendLine("));");
        s.AppendLine();
    }

    // A factory's form starts empty; an operation's is read from the aggregate through its loader (`ChangeLoad`).
    private static void AppendLoad(StringBuilder s, Operation operation, string input)
    {
        if (operation.Factory)
        {
            s.Append("                static _ => global::System.Threading.Tasks.Task.FromResult<").Append(input).Append("?>(new ").Append(input).AppendLine("()),");
            return;
        }

        s.Append("                cancellationToken => ").Append(operation.Name).AppendLine("Load(id, cancellationToken),");
    }

    // `ChangeLoad(id)`: the fields as the form starts them, read from the stored aggregate — what `Form.For` and the
    // input's own `Of(id)` both fill from, or null when nothing is stored under the id.
    private static void AppendLoader(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        if (operation.Factory)
        {
            return;
        }

        var input = InputName(aggregate, operation);
        s.AppendLine();
        s.Append("    internal static async ").Append(TaskFqn).Append('<').Append(input).Append("?> ").Append(operation.Name).Append("Load(")
            .Append(aggregate.IdType).Append(" id, ").Append(TokenFqn).AppendLine(" cancellationToken) =>");
        s.Append("        await global::Rask.Data.GeneratedModelWrites.Find<").Append(aggregate.FullyQualifiedName)
            .Append(">(id!, cancellationToken) is { } aggregate ? new ")
            .Append(input).Append("(id, ").Append(aggregate.Versioned ? "aggregate.Version" : "0").Append(')');
        var fills = operation.Parameters.Where(static p => p.Field!.Fill is not null)
            .Select(static p => p.Field!.Property + " = " + p.Field.Fill).ToList();
        if (fills.Count > 0)
        {
            s.Append(" { ").Append(string.Join(", ", fills)).Append(" }");
        }

        s.AppendLine(" : null;");
    }

    // `await ProductChangeInput.Of(id)`: the fields filled as `Form.For(Product.Change, id)` fills them — what a test
    // hands `Test.FormShows(…)` to start from the stored aggregate rather than from nothing. Left out when a field is
    // itself named `Of`, which the method would clash with.
    private static void AppendOf(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        if (operation.Factory || operation.Parameters.Any(static p => string.Equals(p.Field!.Property, "Of", StringComparison.Ordinal)))
        {
            return;
        }

        var input = InputName(aggregate, operation);
        s.Append("    /// <summary>The fields as <c>Form.For(").Append(aggregate.Name).Append('.').Append(operation.Name)
            .AppendLine(", id)</c> starts them: read from the stored aggregate, at the version it is at.</summary>");
        s.AppendLine("    /// <param name=\"id\">The aggregate the form changes.</param>");
        s.AppendLine("    /// <param name=\"cancellationToken\">Cancels the read.</param>");
        s.AppendLine("    /// <returns>The fields, filled from what is stored.</returns>");
        s.AppendLine("    /// <exception cref=\"global::System.InvalidOperationException\">Nothing is stored under <paramref name=\"id\" />.</exception>");
        s.Append("    public static async ").Append(TaskFqn).Append('<').Append(input).Append("> Of(").Append(aggregate.IdType)
            .Append(" id, ").Append(TokenFqn).AppendLine(" cancellationToken = default) =>");
        s.Append("        await ").Append(aggregate.Name).Append("OperationForms.").Append(operation.Name).Append("Load(id, cancellationToken) ?? ")
            .Append("throw new global::System.InvalidOperationException($\"No ").Append(aggregate.Name)
            .Append(" {id} is stored, so ").Append(input).Append(".Of(id) has nothing to fill the fields from: store it first, as Form.For(")
            .Append(aggregate.Name).Append('.').Append(operation.Name).AppendLine(", id) reads it.\");");
        s.AppendLine();
    }

    private static void AppendSubmit(StringBuilder s, OperatedAggregate aggregate, Operation operation, bool marked)
    {
        var arguments = string.Join(", ", operation.Parameters.Select(static p => Argument(p)));
        s.Append("                async (input, cancellationToken) =>").AppendLine();
        s.AppendLine("                {");
        s.Append("                    var failures = new ").Append(FailureListFqn).AppendLine("();");
        s.Append("                    if (!").Append(operation.Name).Append("Read(input, failures").Append(Outs(operation)).AppendLine("))");
        s.AppendLine("                    {");
        s.AppendLine("                        throw new global::Rask.Cqrs.RaskValidationException(failures);");
        s.AppendLine("                    }");
        s.AppendLine();
        s.Append("                    await operation(").Append(marked ? "default, " : "");
        if (!operation.Factory)
        {
            s.Append("input.Id, ");
            if (aggregate.Versioned)
            {
                s.Append("input.Version, ");
            }
        }

        s.Append(arguments.Length > 0 ? arguments + ", " : "").AppendLine("cancellationToken);");
        s.AppendLine("                },");
    }

    private static string Outs(Operation operation) =>
        string.Concat(operation.Parameters.Select(static p => ", out var " + Argument(p)));

    // What the generated reader, submit and rules name a parameter's made value (`__p_field`): no name a person writes,
    // so a parameter named `field`, `model`, `input`, `failures` or `operation` shadows none they declare themselves.
    private static string Argument(OperationParameter parameter) => "__p_" + parameter.Name.TrimStart('@');

    // The fields made into the operation's arguments: each value object through its rules, every refusal collected.
    private static void AppendReader(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var input = InputName(aggregate, operation);
        s.AppendLine();
        s.Append("    private static bool ").Append(operation.Name).Append("Read(").Append(input).Append(" input, ").Append(FailureListFqn).Append(" failures");
        foreach (var parameter in operation.Parameters)
        {
            s.Append(", out ").Append(parameter.Type).Append(' ').Append(Argument(parameter));
        }

        s.AppendLine(")");
        s.AppendLine("    {");
        foreach (var parameter in operation.Parameters)
        {
            var field = parameter.Field!;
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

        foreach (var field in operation.Parameters.Select(static p => p.Field!))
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
        var given = "input." + field.Property;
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

    // An empty field keeps; a ticked Clear clears; a value typed in is set, made through its value object's rules.
    private static string ChangeMade(FormField field, string change)
    {
        var given = "input." + field.Property;
        var name = SymbolDisplay.FormatLiteral(field.Property, quote: true);
        var rest = field.Clearable
            ? "input." + field.Property + "Cleared ? " + change + ".Clear : " + change + ".Keep"
            : change + ".Keep";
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
        return filled + " ? " + change + ".Set(" + made + ") : " + rest;
    }

    // Per model — the form's own, and each group's and each row's — what each field is told and which must be filled.
    private static void AppendShapesAndRequired(StringBuilder s, Operation operation)
    {
        var fields = operation.Parameters.Select(static p => p.Field!).ToList();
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

    // Each nested model's type, as `typeof(…)`; the form walks their properties to name a row's field (`Parts[1].Quantity`).
    private static IEnumerable<(string Key, string Type)> NestedModels(OperatedAggregate aggregate, Operation operation)
    {
        var input = InputName(aggregate, operation);
        foreach (var field in operation.Parameters.Select(static p => p.Field!))
        {
            if ((field.Group?.Model ?? field.Rows?.Model) is { } model)
            {
                yield return (operation.Name + field.Property, input + "." + model);
            }

            foreach (var (key, member) in RowGroups(operation.Name, field))
            {
                yield return (key, input + "." + member.Group!.Model);
            }
        }
    }

    // The operation's dry run, asked as the store's rules are: as each field is committed and once more on submit.
    private static void AppendRules(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var input = InputName(aggregate, operation);
        var arguments = string.Join(", ", operation.Parameters.Select(static p => Argument(p)));
        s.AppendLine();
        s.Append("    private sealed class ").Append(operation.Name).AppendLine("Rules : global::Rask.Core.Forms.IStoreRules");
        s.AppendLine("    {");
        s.Append("        public async global::System.Threading.Tasks.ValueTask<global::System.Collections.Generic.IReadOnlyList<").Append(FailureFqn)
            .Append(">> Check(object model, string? field, ").Append(TokenFqn).AppendLine(" cancellationToken)");
        s.AppendLine("        {");
        s.Append("            var input = (").Append(input).AppendLine(")model;");
        s.Append("            var failures = new ").Append(FailureListFqn).AppendLine("();");
        s.Append("            if (!").Append(operation.Name).Append("Read(input, failures").Append(Outs(operation)).AppendLine("))");
        s.AppendLine("            {");
        s.AppendLine("                return failures;");
        s.AppendLine("            }");
        s.AppendLine();
        s.Append("            return await ").Append(aggregate.FullyQualifiedName).Append(".DryRun").Append(operation.Name).Append('(');
        if (!operation.Factory)
        {
            s.Append("input.Id, ");
            if (aggregate.Versioned)
            {
                s.Append("input.Version, ");
            }
        }

        s.Append(arguments.Length > 0 ? arguments + ", " : "").AppendLine("cancellationToken).ConfigureAwait(false);");
        s.AppendLine("        }");
        s.AppendLine("    }");
    }
}
