using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// R6a: an aggregate's editor over its list — `Driver.Editor(saved: d => …, deleted: () => …)[f => …]` — a static extension
// on the aggregate, as its entries are. Its fields are written once over the model the aggregate's create and update share
// (`DriverInput`), when they take the same fields; the routes generator gives the page that calls it `/new` and
// `/{id}/edit`. An aggregate whose create and update take different fields still gets one, and writes its two forms:
// `.New(Form.For(Driver.Register)[…]).Edit(id => Form.For(Driver.Change, id)[…])`.
public sealed partial class OperationGenerator
{
    private const string UpdateOperation = "Update";

    private const string CreateOperation = "Create";

    /// <summary>The create and update an aggregate's editor draws.</summary>
    /// <param name="Name">The aggregate's name as its editor's heading says it: its <c>[DisplayName]</c>, else its type name in words.</param>
    /// <param name="Create">The factory a new record is made with — the one the aggregate has, or the one named Create — or null.</param>
    /// <param name="Update">The operation named Update, or null.</param>
    /// <param name="Shared">Whether the two take the same fields, so one model (<c>DriverInput</c>) is both forms'.</param>
    private sealed record EditorShape(string Name, string? Create, string? Update, bool Shared);

    private static EditorShape EditorShapeOf(INamedTypeSymbol aggregate, List<Operation> operations)
    {
        // Overloads share a form: the first declared of each name is the one a form is made for.
        var formed = operations.Where(static o => o.Parameters.All(static p => p.Field is not null))
            .GroupBy(static o => o.Name, StringComparer.Ordinal)
            .Select(static g => g.First())
            .ToList();
        var factories = formed.Where(static o => o.Factory).ToList();
        var create = factories.Count == 1
            ? factories[0]
            : factories.FirstOrDefault(static o => string.Equals(o.Name, CreateOperation, StringComparison.Ordinal));
        var update = formed.FirstOrDefault(static o => !o.Factory && string.Equals(o.Name, UpdateOperation, StringComparison.Ordinal));
        return new EditorShape(
            DisplayNameOf(aggregate),
            create?.Name,
            update?.Name,
            create is not null && update is not null && SameFields(create, update));
    }

    // Its `[DisplayName("Sofőr")]`, as it is written; else its type name in words, lowered: `VehicleCategory` → "vehicle category".
    private static string DisplayNameOf(INamedTypeSymbol aggregate)
    {
        var declared = aggregate.GetAttributes()
            .FirstOrDefault(static a => string.Equals(a.AttributeClass?.ToDisplayString(), "System.ComponentModel.DisplayNameAttribute", StringComparison.Ordinal));
        if (declared is { ConstructorArguments.Length: 1 } && declared.ConstructorArguments[0].Value is string { Length: > 0 } name)
        {
            return name;
        }

        var words = new StringBuilder();
        var type = aggregate.Name;
        for (var i = 0; i < type.Length; i++)
        {
            if (i > 0 && char.IsUpper(type[i]) && !char.IsUpper(type[i - 1]))
            {
                words.Append(' ');
            }

            words.Append(type[i]);
        }

        return words.ToString().ToLowerInvariant();
    }

    // The same fields: one of each name, each held, checked and drawn alike — whatever model each fills.
    private static bool SameFields(Operation create, Operation update)
    {
        var created = create.Parameters.Select(static p => FieldKey(p.Field!)).OrderBy(static k => k, StringComparer.Ordinal).ToList();
        var updated = update.Parameters.Select(static p => FieldKey(p.Field!)).OrderBy(static k => k, StringComparer.Ordinal).ToList();
        return created.SequenceEqual(updated, StringComparer.Ordinal);
    }

    // A field as a form draws and reads it: not what fills it from a stored aggregate, nor what it starts from, nor its words,
    // nor whether a file must be picked, which a stored one need not be.
    private static string FieldKey(FormField field)
    {
        var key = new StringBuilder()
            .Append(field.Property).Append('|').Append(field.PropertyType).Append('|').Append(field.ValueObject).Append('|')
            .Append(field.Optional).Append(field.Required && !field.Attachment).Append(field.Text).Append(field.Lifted).Append(field.Clearable)
            .Append(field.Attachment).Append(field.Gated).Append(field.Values).Append('|')
            .Append(field.Change).Append('|').Append(field.Shape).Append('|');
        if (field.Group is { } group)
        {
            key.Append("group ").Append(group.Type).Append(group.Range).Append('{')
                .Append(string.Join(";", group.Members.Select(FieldKey))).Append('}');
        }

        if (field.Rows is { } rows)
        {
            key.Append("rows ").Append(rows.Spec).Append('{').Append(string.Join(";", rows.Members.Select(FieldKey))).Append('}');
        }

        return key.ToString();
    }

    // The operation with the model its fields fill named afresh: `new DriverUpdateInput.PartsRow` → `new DriverInput.PartsRow`.
    private static Operation Renamed(Operation operation, string from, string to) =>
        operation with
        {
            Parameters = new EquatableArray<OperationParameter>(operation.Parameters
                .Select(p => p.Field is { Fill: { } fill } field
                    ? p with { Field = field with { Fill = fill.Replace("new " + from + ".", "new " + to + ".") } }
                    : p)
                .ToList()),
        };

    // Whether the operation fills the model its aggregate's create and update share.
    private static bool SharesInput(OperatedAggregate aggregate, Operation operation) =>
        aggregate.Editor is { Shared: true } editor &&
        (operation.Factory
            ? string.Equals(operation.Name, editor.Create, StringComparison.Ordinal)
            : string.Equals(operation.Name, editor.Update, StringComparison.Ordinal));

    // Whether the aggregate gets an editor: Rask.Ui is there, and it has a form to make a record or one to change it.
    private static bool Edited(OperatedAggregate aggregate) =>
        aggregate.Dialog && aggregate.Forms && (aggregate.Editor.Create is not null || aggregate.Editor.Update is not null);

    // `Driver.Editor(saved: d => …, deleted: () => …)`: the editor, handed how to read an address's id, the two forms over
    // the shared model, and the Delete of an aggregate that can be deleted.
    private static void AppendEditor(StringBuilder s, OperatedAggregate aggregate)
    {
        var editor = aggregate.Editor;
        var input = editor.Shared ? aggregate.Name + "Input" : "object";
        var types = aggregate.FullyQualifiedName + ", " + aggregate.IdType + ", " + input;
        var forms = aggregate.Name + "OperationForms";
        var missing = "global::Rask.Data.GeneratedOperations.Missing<" + aggregate.FullyQualifiedName + ">";
        var parse = string.Equals(aggregate.IdType, "string", StringComparison.Ordinal)
            ? "static text => text"
            : "static text => " + aggregate.IdType.TrimEnd('?') + ".TryParse(text, out var id) ? id : throw " + missing + "(text)";

        s.AppendLine();
        s.Append("    extension(").Append(aggregate.FullyQualifiedName).AppendLine(")");
        s.AppendLine("    {");
        s.Append("        /// <summary>The editor of a <c>").Append(aggregate.Name)
            .AppendLine("</c> over the list that draws it, at the list's <c>/new</c> and <c>/{id}/edit</c>: its fields go in its indexer.</summary>");
        s.Append("        /// <param name=\"saved\">What runs once a form has saved, handed the saved <c>").Append(aggregate.Name).AppendLine("</c>.</param>");
        s.AppendLine("        /// <param name=\"deleted\">What runs once the record is deleted.</param>");
        s.AppendLine("        /// <returns>The editor.</returns>");
        s.Append("        public static global::Rask.UiAggregateEditor<").Append(types).Append("> Editor(global::System.Action<")
            .Append(aggregate.FullyQualifiedName).AppendLine(">? saved = null, global::System.Action? deleted = null) =>");
        s.Append("            global::Rask.UiAggregateEditors.Of(new global::Rask.UiAggregateEditorWiring<").Append(types).AppendLine(">(");
        s.Append("                ").Append(SymbolDisplay.FormatLiteral(editor.Name, quote: true)).AppendLine(",");
        s.Append("                ").Append(parse).AppendLine(",");
        s.Append("                static id => ").Append(missing).AppendLine("(id!),");
        s.Append("                static (id, cancellationToken) => global::Rask.Data.GeneratedOperations.Stored<").Append(aggregate.FullyQualifiedName)
            .AppendLine(">(id!, cancellationToken),");
        if (editor.Shared)
        {
            s.Append("                static () => ").Append(forms).Append(".For(default(global::Rask.Core.RaskSeed_Form), ")
                .Append(aggregate.FullyQualifiedName).Append('.').Append(CreateEntry(aggregate, editor)).AppendLine("),");
            s.Append("                static id => ").Append(forms).Append(".For(default(global::Rask.Core.RaskSeed_Form), ")
                .Append(aggregate.FullyQualifiedName).Append('.').Append(editor.Update).AppendLine(", id),");
        }
        else
        {
            s.AppendLine("                null,");
            s.AppendLine("                null,");
        }

        AppendEditorDelete(s, aggregate);
        s.AppendLine("                saved,");
        s.AppendLine("                deleted));");
        s.AppendLine("    }");
    }

    // The Delete of the record the address names: tried as it is stored now (a record deleted meanwhile says it is gone),
    // then deleted at the version stored now; none for an aggregate that cannot be deleted.
    private static void AppendEditorDelete(StringBuilder s, OperatedAggregate aggregate)
    {
        // The app's user is deleted through its account's entry, which ends its sessions and passkeys with it.
        if (aggregate.Account is { Delete: true } account)
        {
            s.Append("                static (id, cancellationToken) => global::Rask.Data.GeneratedOperations.TryRemoveAsStored<")
                .Append(aggregate.FullyQualifiedName).AppendLine(">(id!, cancellationToken),");
            s.Append("                static (id, cancellationToken) => ").Append(aggregate.FullyQualifiedName).AppendLine(".Delete(id, cancellationToken),");
            s.Append("                static () => global::Rask.Data.GeneratedOperations.Admits(").Append(RuleReference(aggregate, account.DeleteRule)).AppendLine("),");
            return;
        }

        if (aggregate.Delete is null)
        {
            s.AppendLine("                null,");
            s.AppendLine("                null,");
            s.AppendLine("                static () => false,");
            return;
        }

        s.Append("                static (id, cancellationToken) => global::Rask.Data.GeneratedOperations.TryRemoveAsStored<")
            .Append(aggregate.FullyQualifiedName).AppendLine(">(id!, cancellationToken),");
        s.AppendLine("                static async (id, cancellationToken) =>");
        s.AppendLine("                {");
        if (aggregate.Versioned)
        {
            s.Append("                    var aggregate = await global::Rask.Data.GeneratedOperations.Stored<").Append(aggregate.FullyQualifiedName)
                .AppendLine(">(id!, cancellationToken).ConfigureAwait(false);");
        }

        s.Append("                    await ").Append(aggregate.FullyQualifiedName).Append(".Delete(id, ")
            .Append(aggregate.Versioned ? "aggregate.Version, " : "").AppendLine("cancellationToken).ConfigureAwait(false);");
        s.AppendLine("                },");
        s.Append("                static () => global::Rask.Data.GeneratedOperations.Admits(").Append(RuleReference(aggregate, aggregate.Delete.Rule)).AppendLine("),");
    }

    // The store's rules of the shared model: the create's for a new record, the update's for a stored one.
    private static void AppendSharedRules(StringBuilder s, OperatedAggregate aggregate)
    {
        var editor = aggregate.Editor;
        var input = aggregate.Name + "Input";
        s.AppendLine();
        s.AppendLine("    private sealed class InputRules : global::Rask.Core.Forms.IStoreRules");
        s.AppendLine("    {");
        s.Append("        public global::System.Threading.Tasks.ValueTask<global::System.Collections.Generic.IReadOnlyList<").Append(FailureFqn)
            .Append(">> Check(object model, string? field, ").Append(TokenFqn).AppendLine(" cancellationToken) =>");
        s.Append("            ((").Append(input).Append(")model).IsNew ? new ").Append(editor.Create).Append("Rules().Check(model, field, cancellationToken) : new ")
            .Append(editor.Update).AppendLine("Rules().Check(model, field, cancellationToken);");
        s.AppendLine("    }");
    }
}
