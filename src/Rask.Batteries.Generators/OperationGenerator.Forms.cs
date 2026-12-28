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

        /// <summary>Whether its value may be taken away: a × in the field (<c>{Property}Cleared</c>).</summary>
        public bool Clearable { get; init; }

        /// <summary>
        ///     The aggregate's property a field never read back keeps when it is left empty — a <c>Secret</c>, a
        ///     <c>Password</c>, an <c>Attachment</c> the operation takes as the plain value — or null. The form hands the
        ///     entry a <see cref="Change" /> of it, which the entry's hidden overload makes the final value of, off the
        ///     loaded aggregate.
        /// </summary>
        public string? Kept { get; init; }

        /// <summary>The aggregate's property whether a value is stored is read off (<c>{Property}Stored</c>), or null.</summary>
        public string? StoredFrom { get; init; }

        /// <summary>The C# of what a control bound to it is told (<c>DriverName.__Field</c>), or null for nothing.</summary>
        public string? Shape { get; init; }

        /// <summary>Whether a value type is held as its nullable twin, and so refused as required when left empty.</summary>
        public bool Lifted { get; init; }

        /// <summary>
        ///     The C# a field nothing fills starts from: the parameter's declared default, or the initializer of the member a
        ///     create writes; null for none.
        /// </summary>
        public string? Default { get; init; }

        /// <summary>The same for the operation's request, where a group is the request's own nested type; null for as <see cref="Default" /> says.</summary>
        public string? RequestDefault { get; init; }

        /// <summary>The fields of a value object of several values, or null for a field of one value.</summary>
        public FormGroup? Group { get; init; }

        /// <summary>The rows of a list, or null for a field of one value.</summary>
        public FormRows? Rows { get; init; }

        /// <summary>Whether it is a <c>Rask.Storage.Attachment</c>: a file picked into the field, stored with the row.</summary>
        public bool Attachment { get; init; }

        /// <summary>Whether the aggregate gates the member it writes (<c>b.Gated</c>): hidden, and unread, while shut.</summary>
        public bool Gated { get; init; }

        /// <summary>
        ///     The rule of the generated <c>Update</c>'s member it writes, one that carries <c>[Authorize]</c> — the name of
        ///     the operations class's field (<c>__Truck_PriceRule</c>): shown read-only to anyone the rule does not admit,
        ///     whose save keeps the stored value. Null for a field anyone writes.
        /// </summary>
        public string? Locked { get; init; }

        /// <summary>Whether it holds a list of plain values — the ids of links — handed on as it is.</summary>
        public bool Values { get; init; }

        /// <summary>Whether what holds it tracks that it was set, as the initializer it starts at cannot be said again (EntryValue.Unsaid).</summary>
        public bool Unsaid { get; init; }

        /// <summary>Whether a create that leaves it out gives it nothing: it may not be null and starts at no value (EntryValue.Needed).</summary>
        public bool Needed { get; init; }

        /// <summary>
        ///     Whether it is a reference handed on as it is held, null while empty: a <c>Country</c> or a code, which a control picks
        ///     — or a value no form field holds, which the request alone carries (PlainFieldOf): no control, no Form.For.
        /// </summary>
        public bool Plain { get; init; }

        /// <summary>
        ///     The <c>[Display]</c> the field's property carries, written out — the parameter's, else the aggregate
        ///     property's it writes — so its label, its help and every message about it say what the domain named it.
        /// </summary>
        public string? Naming { get; init; }

        /// <summary>
        ///     What the operation's request (<c>Supply.UpdateRequest</c>) is filled with, read off <c>aggregate</c>: a group's or a
        ///     list's rows built as the request's own nested types; null for a field filled as <see cref="Fill" /> says.
        /// </summary>
        public string? RequestFill { get; init; }
    }

    private static FormField? FieldOf(EntryValue value, INamedTypeSymbol aggregate)
    {
        var input = InputName(aggregate.Name, value.Operation);
        var request = RequestName(aggregate.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), value.Operation);
        FormField? field;
        if (value.Ids is { } ids)
        {
            field = IdsFieldOf(value, ids);
        }
        else if (value.Rows is not null)
        {
            field = RowsFieldOf(value, aggregate, input, request);
        }
        else
        {
            field = ParameterFieldOf(value, aggregate) ?? GroupFieldOf(value, aggregate, input, request) ?? RowsFieldOf(value, aggregate, input, request);
        }

        if (field is not null && DisplayedBy(value, aggregate) is { } display)
        {
            field = field with { Naming = DisplaySource.Written(display) };
        }

        if (field is not null && value.Unsaid)
        {
            field = field with { Unsaid = true };
        }

        // The mapping keeps or starts a list nothing was said of; a parameter that takes one says itself whether it may be left out.
        if (field is not null && value.Needed && (field is { Rows: null, Values: false } || value.Defaulted is not null))
        {
            field = field with { Needed = true };
        }

        if (field is { Rows: null, Values: false } && LockedRule(value, aggregate) is { } locked)
        {
            field = field with { Locked = locked };
        }

        return field is { Rows: null } && GatedNames(aggregate).Contains(field.Property) ? field with { Gated = true } : field;
    }

    // A value of the generated Update made from a member that carries [Authorize]: the field its rule is kept in, which the
    // Update's write of it asks (DefaultBuilder.Guarded). A written operation's parameter is the author's to check.
    private static string? LockedRule(EntryValue value, INamedTypeSymbol aggregate) =>
        string.Equals(value.Operation, UpdateName, StringComparison.Ordinal) &&
        value.Annotated is IPropertySymbol property &&
        AggregateShape.IsAggregate(property.ContainingType) &&
        RuleOn(property) is { Grants.Count: > 0 }
            ? "__" + aggregate.Name + "_" + property.Name + "Rule"
            : null;

    // The [Display] a value is named by: its own — the parameter's, or the property a default entry is made from — else
    // that of the aggregate's property of its name, which the entry writes (`VehicleId vehicle` → `Vehicle`).
    private static AttributeData? DisplayedBy(EntryValue value, INamedTypeSymbol aggregate) =>
        DisplaySource.DisplayOf(value.Annotated)
        ?? DisplaySource.DisplayOf(PropertyNamed(aggregate, Capitalised(value.Name)));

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
            if (ValueFieldOf(parameter, bare, aggregate) is not { } field)
            {
                return null;
            }

            var storedFrom = clearable ? StoredProperty(aggregate, parameter.Name, bare) : null;
            return field with
            {
                PropertyType = Optionally(field.PropertyType),
                Optional = true,
                Required = false,
                Lifted = false,
                Fill = null,
                Change = change.ToDisplayString(TypeFormat),
                Clearable = clearable,
                StoredFrom = storedFrom,
            };
        }

        // A secret, a password or a file the operation takes as it is, over the aggregate's property of its name: the field
        // starts empty and keeps what is stored, the form handing the entry a Change of it.
        if (KeptProperty(parameter, aggregate) is { } kept)
        {
            var bare = parameter.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
            var clearable = parameter.Optional;
            if (ValueFieldOf(parameter, bare, aggregate) is not { } field)
            {
                return null;
            }

            var changeOf = "global::Rask.Values.Change<" + bare.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + (clearable ? "?" : "") + ">";
            return field with
            {
                PropertyType = Optionally(field.PropertyType),
                Optional = true,
                Required = false,
                Lifted = false,
                Fill = null,
                Change = changeOf,
                Clearable = clearable,
                Kept = kept,
                StoredFrom = clearable ? kept : null,
            };
        }

        return ValueFieldOf(parameter, parameter.Type, aggregate);
    }

    // A stored value no form field holds — a record of several values that derives from no Value, a class — held by the
    // request as it is: no control is drawn for it and no Form.For is made (RASK188), but the generated CreateRequest and
    // UpdateRequest still carry it, filled from the aggregate, refused as required when left null and the value may not be.
    private static FormField? PlainFieldOf(EntryValue value, INamedTypeSymbol aggregate)
    {
        // A secret or a password is never carried as it is: it would be read off the aggregate into the request.
        if (value.Ids is not null || value.Rows is not null || value.Type.IsValueType ||
            AggregateShape.IsKeptUnread(value.Type) || AggregateShape.IsHashedValue(value.Type) ||
            value.Type is INamedTypeSymbol { Name: "Change", TypeArguments.Length: 1 })
        {
            return null;
        }

        var property = Capitalised(value.Name);
        var optional = value.Optional || value.Type.NullableAnnotation == NullableAnnotation.Annotated;
        var declared = value.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(TypeFormat);
        var held = aggregate.GetMembers(property).OfType<IPropertySymbol>().FirstOrDefault(static p => !p.IsStatic);
        var fill = held is not null && Same(held.Type, value.Type)
            ? "aggregate." + held.Name
            : null;
        return new FormField(property, Optionally(declared), null, optional, Required: !optional, Text: false, fill)
        {
            Plain = true,
            Default = value.StartsFrom,
            Unsaid = value.Unsaid,
            Needed = value.Needed,
        };
    }

    // The aggregate's property a parameter of a step keeps when its field is left empty: one of its name and type, for a
    // Secret, a Password or an Attachment — none for a factory, which has nothing stored to keep.
    private static string? KeptProperty(EntryValue parameter, INamedTypeSymbol aggregate)
    {
        if (parameter.Annotated is not IParameterSymbol { ContainingSymbol: IMethodSymbol { IsStatic: false } } ||
            !(AggregateShape.IsKeptUnread(parameter.Type) || IsAttachment(parameter.Type)))
        {
            return null;
        }

        // Only over a property alike in whether it may be empty: a required file over one that may hold none is a field
        // that must be filled, not one that keeps nothing.
        return StoredProperty(aggregate, parameter.Name, parameter.Type) is { } kept &&
               PropertyNamed(aggregate, kept) is { } held &&
               IsNullable(held.Type, held.NullableAnnotation) == parameter.Optional
            ? kept
            : null;
    }

    private static bool IsNullable(ITypeSymbol type, NullableAnnotation annotation) =>
        annotation == NullableAnnotation.Annotated || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

    // The aggregate's property of the parameter's name and type, whose value the form says is stored, or null for none.
    private static string? StoredProperty(INamedTypeSymbol aggregate, string parameter, ITypeSymbol type) =>
        PropertyNamed(aggregate, Capitalised(parameter.TrimStart('@'))) is { } held && Same(Bare(held.Type), Bare(type)) ? held.Name : null;

    // What the form holds a parameter as, and hands its entry: a Change of a value it keeps unread, else the parameter's own type.
    private static string FormType(OperationParameter parameter) =>
        parameter.Field is { Kept: not null, Change: { } change } ? change : parameter.Type;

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
            // The mapped Update keeps the stored file while none is picked, so there its field may be left empty.
            var kept = parameter.Annotated is IPropertySymbol && string.Equals(parameter.Operation, UpdateName, StringComparison.Ordinal);
            return new FormField(property, UploadFqn + "?", null, optional, Required: !optional && !kept, Text: false, Fill: null) { Attachment = true };
        }

        // Declared on the aggregate or a base of it: a given key is its Aggregate base's Id.
        var held = PropertyNamed(aggregate, property);
        // A declared default (`int count = 3`) is what the field starts from where nothing is read into it; a null one is empty.
        var field = MemberField(property, parameterType, optional, held, "aggregate", lift: true);
        // What the parameter's own attributes say of its field: `[DataType(DataType.Date)] WallMoment? at` is a day.
        if (field is not null)
        {
            var value = parameterType is INamedTypeSymbol named && OneValueOf(named) is { } inner ? inner : parameterType;
            field = field with { Shape = FieldShapeHints.Annotated(parameter.Annotated, value, field.Shape) };
        }

        return field is null ? null : Started(field, parameterType, parameter.StartsFrom) with { RequestDefault = BlankOf(field, parameter) };
    }

    // The field starting from `start`, the C# of what the member it writes starts at: a value object's field from its one value.
    private static FormField Started(FormField field, ITypeSymbol type, string? start) =>
        field with { Default = start is null || field.ValueObject is null ? start : "(" + start + ")." + OneValueMember((INamedTypeSymbol)type) };

    // The one value a value object holds: the positional parameter of one declared from Text, Number, Integer, Day,
    // Moment or FileValue (its Upload), or of a one-member `record TankSize(int Value) : Value` — whose value is one a field holds as it is.
    private static ITypeSymbol? OneValueOf(INamedTypeSymbol type) =>
        AggregateShape.DeclaredValueBaseOf(type) switch
        {
            "Text" or "Number" or "Integer" or "Day" or "Moment" or "FileValue" => PositionalValueOf(type),
            _ when AggregateShape.IsSecretKind(type) => PositionalValueOf(type),
            "Value" when AggregateShape.HoldsOneValue(type) && PositionalValueOf(type) is { } held && IsFormValue(held) => held,
            _ => null,
        };

    private static ITypeSymbol? PositionalValueOf(INamedTypeSymbol type) =>
        type.InstanceConstructors
            .Where(c => c.Parameters.Length == 1 && !SymbolEqualityComparer.Default.Equals(c.Parameters[0].Type, type))
            .Select(static c => c.Parameters[0].Type)
            .FirstOrDefault();

    // Only the bases a control is drawn for declare what it is told (`__Field`); a `: Value` one declares nothing.
    private static bool DeclaresShape(INamedTypeSymbol type) =>
        AggregateShape.DeclaredValueBaseOf(type) is "Text" or "Number" or "Integer" or "Day" or "Moment" or "FileValue" || AggregateShape.IsSecretKind(type);

    // A value a field holds as it is: text, a number, a day, a bool, an enum, an id — any value type, and a string — or a
    // reference named by its code.
    private static bool IsFormValue(ITypeSymbol type) =>
        type.SpecialType == SpecialType.System_String || type.IsValueType || type.TypeKind == TypeKind.Error || IsCodeValue(type);

    // A value of a fixed set that is a reference, picked in a select, posted and written in JSON as its code: a Country, a
    // Currency, a Culture, or a code of the app's own (`record FuelType : Code`).
    private static bool IsCodeValue(ITypeSymbol type) => AggregateShape.IsIsoCode(type) || AggregateShape.IsCode(type);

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
        if (TakesRequest(operation))
        {
            // The mapped Create and Update are handed the request the form's fields are copied into; its Version is the form's.
            if (!operation.Factory)
            {
                parameters.Add((aggregate.IdType, "id"));
            }

            parameters.Add((RequestName(aggregate, operation), "request"));
            parameters.Add((TokenFqn, "cancellationToken"));
            return parameters;
        }

        if (!operation.Factory)
        {
            parameters.Add((aggregate.IdType, "id"));
            if (aggregate.Versioned)
            {
                parameters.Add(("global::Rask.Values.RowVersion", "version"));
            }
        }

        parameters.AddRange(operation.Parameters.Select(static p => (FormType(p), p.Name)));
        parameters.Add((TokenFqn, "cancellationToken"));
        return parameters;
    }

    private static string EntryResult(OperatedAggregate aggregate, Operation operation) =>
        operation.Factory || operation.ReturnsSelf ? TaskFqn + "<" + aggregate.FullyQualifiedName + ">" : TaskFqn;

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

    // `public delegate Task ChangeEntry(Guid id, RowVersion version, …, CancellationToken cancellationToken);`: the entry of an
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
        var edited = Edited(aggregate);
        // A request written alone, and a generated Create's or Update's whose member no form field holds: requests with no form.
        var alone = aggregate.Requests
            .Concat(aggregate.Operations.Where(o => o is { Synthesized: true, Mapped: true, Account: false } && !formed.Exists(f => f.Operation.Equals(o))))
            .Where(o => RequestReady(aggregate, o))
            .Distinct()
            .ToList();
        if (formed.Count == 0 && !edited && alone.Count == 0)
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
        var requested = Requested(aggregate, formed).Concat(alone).ToList();
        AppendRequests(s, aggregate, requested);
        foreach (var (operation, _) in formed)
        {
            // The shared model is written once, with the update's fields.
            if (!(operation.Factory && SharesInput(aggregate, operation)))
            {
                AppendInput(s, aggregate, operation);
            }
        }

        var forms = aggregate.Name + "OperationForms";
        s.Append("/// <summary>The forms over the operations of <c>").Append(aggregate.Name).AppendLine("</c>: <c>Form.For(…)</c>.</summary>");
        s.AppendLine(HiddenFqn);
        s.Append(aggregate.Accessibility).Append(" static class ").AppendLine(forms);
        s.AppendLine("{");
        if (formed.Count > 0 || requested.Count > 0)
        {
            AppendRegistrations(s, aggregate, formed, requested);
        }

        AppendFormMembers(s, aggregate, formed, alone);
        AppendRequestMembers(s, aggregate, requested);
        if (edited)
        {
            AppendEditor(s, aggregate);
        }

        s.AppendLine("}");
        AppendModelEntries(s, aggregate, requested);
        return s.ToString();
    }

    // Each formed operation's opening, loader, reader, shapes and rules, then what they share.
    private static void AppendFormMembers(
        StringBuilder s, OperatedAggregate aggregate, List<(Operation Operation, bool Marked)> formed, List<Operation> alone)
    {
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
            if (TakesRequest(operation))
            {
                AppendInputRequest(s, aggregate, operation);
            }
        }

        // A request written alone has no form, but its members are told their shapes and which must be filled as a form's are.
        foreach (var operation in alone)
        {
            AppendShapesAndRequired(s, operation);
        }

        if (aggregate.Editor.Shared)
        {
            AppendSharedRules(s, aggregate);
        }

        AppendShapeHelpers(s, [.. formed, .. alone.Select(static o => (o, false))]);
        AppendMarkedEntries(s, aggregate, formed);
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

            // A request that cannot be written is RASK353's or RASK361's to say; there is nothing a form could hand over.
            if (TakesRequest(operation) && !RequestReady(aggregate, operation))
            {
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
            .SelectMany(static f => f.Operation.Parameters.Select(static p => HeldField(p)!))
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

    private static void AppendRegistrations(
        StringBuilder s, OperatedAggregate aggregate, List<(Operation Operation, bool Marked)> formed, List<Operation> requested)
    {
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        // A request's members are bound and its refusals placed by reflection over its public properties, as a model's are.
        var requests = requested.SelectMany(o => NestedModelNames(o).Select(n => RequestName(aggregate, o) + "." + n.Model).Prepend(RequestName(aggregate, o)));
        foreach (var type in formed.SelectMany(f => NestedModels(aggregate, f.Operation)).Select(static n => n.Type).Concat(requests))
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

            AppendOptionalRegistrations(s, input, operation);
            var gated = operation.Parameters.Select(static p => HeldField(p)!).Where(static f => f.Gated).ToList();
            if (gated.Count > 0)
            {
                s.Append("        ").Append(ValidationFqn).Append(".RegisterHiddenFields(typeof(").Append(input).Append("), static property => property switch { ")
                    .Append(string.Join(", ", gated.Select(f => SymbolDisplay.FormatLiteral(f.Property, quote: true) + " => " + ShutCall(aggregate, f))))
                    .AppendLine(", _ => false });");
            }

            AppendReadOnlyRegistration(s, aggregate, operation, input);
            s.Append("        ").Append(ValidationFqn).Append(".RegisterStoreRules(typeof(").Append(input).Append("), static _ => new ")
                .Append(SharesInput(aggregate, operation) ? "Input" : operation.Name).AppendLine("Rules());");
            var clearable = operation.Parameters.Select(static p => HeldField(p)!).Where(static f => f.Clearable).ToList();
            if (clearable.Count > 0)
            {
                s.Append("        ").Append(ValidationFqn).Append(".RegisterClearing(typeof(").Append(input).Append("), static property => property switch { ")
                    .Append(string.Join(", ", clearable.Select(static f => SymbolDisplay.FormatLiteral(f.Property, quote: true) + " => " + SymbolDisplay.FormatLiteral(f.Property + "Cleared", quote: true))))
                    .AppendLine(", _ => null });");
            }
        }

        foreach (var operation in requested)
        {
            AppendRequestRegistrations(s, aggregate, operation);
        }

        s.AppendLine("    }");
        s.AppendLine();
    }

    // The members under an [Authorize] of their own: shown read-only to whom it does not admit, whose save keeps what is stored.
    private static void AppendReadOnlyRegistration(StringBuilder s, OperatedAggregate aggregate, Operation operation, string model)
    {
        var locked = operation.Parameters.Select(static p => HeldField(p)!).Where(static f => f.Locked is not null).ToList();
        if (locked.Count > 0)
        {
            s.Append("        ").Append(ValidationFqn).Append(".RegisterReadOnlyFields(typeof(").Append(model).Append("), static property => property switch { ")
                .Append(string.Join(", ", locked.Select(f => SymbolDisplay.FormatLiteral(f.Property, quote: true) + " => !global::Rask.Data.GeneratedOperations.Admits(" +
                                                             OperationsClass(aggregate) + "." + f.Locked + ")")))
                .AppendLine(", _ => false });");
        }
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

    // `DriverUpdateInput`, or `DriverInput` for the create and update an editor shares one model between.
    private static string InputName(OperatedAggregate aggregate, Operation operation) =>
        SharesInput(aggregate, operation) ? aggregate.Name + "Input" : InputName(aggregate.Name, operation.Name);

    private static string InputName(string aggregate, string operation) => aggregate + operation + "Input";

    // How the fields start: a new aggregate's (the shared model) and a stored one's, read at its version.
    private static void AppendInputStarts(StringBuilder s, OperatedAggregate aggregate, Operation operation, string input)
    {
        if (SharesInput(aggregate, operation))
        {
            s.AppendLine("    /// <summary>Starts the fields of a new aggregate: what its create's form fills.</summary>");
            s.Append("    public ").Append(input).AppendLine("() => (Id, IsNew) = (default!, true);");
            s.AppendLine();
            s.AppendLine("    /// <summary>Whether the fields make a new aggregate rather than change a stored one.</summary>");
            s.AppendLine("    internal bool IsNew { get; }");
            s.AppendLine();
        }

        if (!operation.Factory)
        {
            s.AppendLine("    /// <summary>Starts the fields of the aggregate with <paramref name=\"id\" />, read at <paramref name=\"version\" />.</summary>");
            s.AppendLine("    /// <param name=\"id\">The aggregate the form changes.</param>");
            s.AppendLine("    /// <param name=\"version\">The version it was read at.</param>");
            s.Append("    public ").Append(input).Append('(').Append(aggregate.IdType).Append(" id, global::Rask.Values.RowVersion version) => (Id, ")
                .Append(aggregate.Versioned ? "__version" : "Version").AppendLine(") = (id, version);");
            s.AppendLine();
            s.AppendLine("    /// <summary>The aggregate the form changes: never a field.</summary>");
            s.Append("    public ").Append(aggregate.IdType).AppendLine(" Id { get; }");
            s.AppendLine();
            s.AppendLine("    /// <summary>The version the aggregate was read at: never a field.</summary>");
            s.AppendLine(aggregate.Versioned
                ? "    public global::Rask.Values.RowVersion Version => __version;"
                : "    public global::Rask.Values.RowVersion Version { get; }");
            s.AppendLine();
            if (aggregate.Versioned)
            {
                AppendStoredFields(s, aggregate, operation);
            }

            AppendOf(s, aggregate, operation);
        }
    }

    private static void AppendInput(StringBuilder s, OperatedAggregate aggregate, Operation operation)
    {
        var input = InputName(aggregate, operation);
        s.Append("/// <summary>The fields of a form over <c>").Append(aggregate.Name).Append('.').Append(operation.Name)
            .AppendLine("(…)</c>: one per parameter.</summary>");
        s.AppendLine(HiddenFqn);
        s.Append("[global::Rask.Core.Forms.FormOver(typeof(").Append(aggregate.FullyQualifiedName).AppendLine("))]");
        s.Append(aggregate.Accessibility).Append(" sealed class ").Append(input)
            .AppendLine(!operation.Factory && aggregate.Versioned ? " : " + StoredFieldsFqn : "");
        s.AppendLine("{");
        AppendInputStarts(s, aggregate, operation, input);
        var unsaid = UnsaidInputs(aggregate, operation);
        foreach (var parameter in operation.Parameters)
        {
            var field = HeldField(parameter)!;
            field = field with { Unsaid = unsaid.Contains(field.Property) };
            AppendProperty(s, "    ", field, "What <c>" + operation.Name + "</c> is given as <c>" + parameter.Name.TrimStart('@') + "</c>.", FlagOf(field, touched: false));
            AppendSetFlag(s, "    ", field);
            if (field.Clearable)
            {
                s.Append("    /// <summary>Whether <c>").Append(field.Property).AppendLine("</c> is to be cleared on save rather than kept: the × in its field.</summary>");
                s.Append("    public bool ").Append(field.Property).AppendLine("Cleared { get; set; }");
                s.AppendLine();
            }

            if (field.StoredFrom is not null)
            {
                s.Append("    /// <summary>Whether a value is stored for <c>").Append(field.Property)
                    .AppendLine("</c>, which its × clears: what the field says without ever holding it.</summary>");
                s.Append("    public bool ").Append(field.Property).AppendLine("Stored { get; init; }");
                s.AppendLine();
            }
        }

        foreach (var field in operation.Parameters.Select(static p => HeldField(p)!))
        {
            if (field.Group is { } group)
            {
                AppendNested(s, group.Model, "The fields of <c>" + field.Property + "</c>: one per member of the value object.", group.Members, unsaid.Contains(field.Property));
            }
            else if (field.Rows is { } rows)
            {
                AppendNested(s, rows.Model, "One row of <c>" + field.Property + "</c>: add one with <c>" + field.Property + ".Add(new())</c>.", rows.Members);
                foreach (var (_, member) in RowGroups(operation.Name, field))
                {
                    AppendNested(s, member.Group!.Model, "The fields of a row's <c>" + member.Property + "</c>: one per member of the value object.", member.Group.Members,
                        member.Unsaid);
                }
            }
        }

        s.AppendLine("}");
        s.AppendLine();
    }

    // The property a field is held in; one that sets `flag` too when it is told of being set (OperationGenerator.SetMembers.cs).
    private static void AppendProperty(StringBuilder s, string indent, FormField field, string summary, string? flag = null, bool request = false)
    {
        s.Append(indent).Append("/// <summary>").Append(summary).AppendLine("</summary>");
        if (field.Naming is { } naming)
        {
            s.Append(indent).AppendLine(naming);
        }

        // On a request `Address = null` is a group with nothing in it, so a control may still be bound to a member of it.
        var grouped = request && field.Group is not null;
        var given = grouped ? "value ?? new()" : "value";
        if (grouped)
        {
            s.Append(indent).AppendLine("[global::System.Diagnostics.CodeAnalysis.AllowNull]");
        }

        var told = flag is null ? "" : " " + flag + " = true;";
        s.Append(indent).Append("public ").Append(field.PropertyType).Append(' ').Append(field.Property)
            .Append(flag is null && !grouped ? " { get; set; }" : " { get; set { field = " + given + ";" + told + " } }");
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

    private static void AppendNested(StringBuilder s, string model, string summary, EquatableArray<FormField> members, bool touched = false)
    {
        s.Append("    /// <summary>").Append(summary).AppendLine("</summary>");
        s.Append("    public sealed class ").AppendLine(model);
        s.AppendLine("    {");
        foreach (var member in members)
        {
            AppendProperty(s, "        ", member, "Its <c>" + member.Property + "</c>.", FlagOf(member, touched));
            AppendSetFlag(s, "        ", member);
        }

        AppendTouched(s, "        ", touched);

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
        if (TakesRequest(operation))
        {
            AppendRequestSubmit(s, operation);
        }
        else
        {
            AppendSubmit(s, aggregate, operation, marked);
        }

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
        s.Append("        await global::Rask.Data.GeneratedModelWrites.FindOrDefault<").Append(aggregate.FullyQualifiedName)
            .Append(">(id!, cancellationToken) is { } aggregate ? new ")
            .Append(input).Append("(id, ").Append(aggregate.Versioned ? "aggregate.Version" : "default").Append(')');
        var fills = operation.Parameters.Where(static p => HeldField(p)!.Fill is not null)
            .Select(static p => HeldField(p)!.Property + " = " + HeldField(p)!.Fill)
            .Concat(operation.Parameters.Where(static p => HeldField(p)!.StoredFrom is not null)
                .Select(static p => HeldField(p)!.Property + "Stored = aggregate." + HeldField(p)!.StoredFrom + " is not null"))
            .ToList();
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
        if (operation.Factory || operation.Parameters.Any(static p => string.Equals(HeldField(p)!.Property, "Of", StringComparison.Ordinal)))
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
        s.AppendLine("                        throw global::Rask.Data.GeneratedOperations.Refused(failures);");
        s.AppendLine("                    }");
        s.AppendLine();
        // What the form saved goes to its host (an aggregate's editor hands it to `saved:`): the aggregate an entry hands
        // back, else the id it changed, which the host reads the aggregate by only when it wants it.
        var returns = operation.Factory || operation.ReturnsSelf;
        s.Append(returns ? "                    return await operation(" : "                    await operation(").Append(marked ? "default, " : "");
        if (!operation.Factory)
        {
            s.Append("input.Id, ");
            if (aggregate.Versioned)
            {
                s.Append("input.Version, ");
            }
        }

        s.Append(arguments.Length > 0 ? arguments + ", " : "").AppendLine("cancellationToken);");
        if (!returns)
        {
            s.AppendLine("                    return input.Id;");
        }

        s.AppendLine("                },");
    }

    private static string Outs(Operation operation) =>
        string.Concat(operation.Parameters.Select(static p => ", out var " + Argument(p)));

    // What the generated reader, submit and rules name a parameter's made value (`__p_field`): no name a person writes,
    // so a parameter named `field`, `model`, `input`, `failures` or `operation` shadows none they declare themselves.
    private static string Argument(OperationParameter parameter) => "__p_" + parameter.Name.TrimStart('@');

    // The fields made into the operation's arguments: each value object through its rules, every refusal collected.
    private static void AppendReader(StringBuilder s, OperatedAggregate aggregate, Operation operation) =>
        AppendReader(s, aggregate, operation, InputName(aggregate, operation), request: false);

    // The same over the operation's request (`Supply.UpdateRequest`), whose number or id is held empty behind its plain member.
    private static void AppendReader(StringBuilder s, OperatedAggregate aggregate, Operation operation, string input, bool request)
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
            var made = UnlessUnfilled(operation, field, Made(operation, field, request), request);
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
                AppendGroupMade(s, input, operation, field, request);
            }
            else if (field.Rows is not null)
            {
                AppendRowsMade(s, input, operation, field, request);
            }
        }
    }

    private static string Made(Operation operation, FormField field, bool request)
    {
        var name = SymbolDisplay.FormatLiteral(field.Property, quote: true);
        var given = Held("input", field, request);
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

    // Per model — the form's own, and each group's and each row's — what each field is told and which must be filled.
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

    // Each nested model's type, as `typeof(…)`; the form walks their properties to name a row's field (`Parts[1].Quantity`).
    private static IEnumerable<(string Key, string Type)> NestedModels(OperatedAggregate aggregate, Operation operation)
    {
        var input = InputName(aggregate, operation);
        foreach (var field in operation.Parameters.Select(static p => HeldField(p)!))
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

    // The operation's dry run, asked as the store's rules are: as each field is committed and once more on submit. Tried on
    // the aggregate as it stands now: the save compares the version, and the form answers a stale one (OperationForm.Stale.cs).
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
                s.Append("default(global::Rask.Values.RowVersion?), ");
            }
        }

        // A create's is tried as it is made: a member nothing set left where its initializer put it.
        s.Append(arguments.Length > 0 ? arguments + ", " : "").Append(ToldUnset(aggregate, operation)).AppendLine("cancellationToken).ConfigureAwait(false);");
        s.AppendLine("        }");
        s.AppendLine("    }");
    }
}
