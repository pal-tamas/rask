using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// What an aggregate's CreateRequest and UpdateRequest both have, as an interface both implement: `Company.IRequest`. One method then draws the fields of
// both windows, `Fields(Company.IRequest r) => [Ui.Field.Bind(() => r.ZipCode), …]`, and the form behind each still goes by its own request: its rules,
// its required marks and its messages are found by the object, never by the interface (ExpressionAccessor.Parse).
//
// A row and a value object of several values are a class of each request, so they are shared as an interface of their own, and a list of rows as one that
// adds and removes them.
public sealed partial class OperationGenerator
{
    /// <summary>What both requests of an aggregate have: <c>Company.IRequest</c>.</summary>
    private const string SharedName = "IRequest";

    /// <summary>A list of rows of either request, which makes the row it adds.</summary>
    private const string SharedRowsFqn = "global::Rask.Core.Forms.IRequestRows";

    private const string SharedRowsOverFqn = "global::Rask.Core.Forms.RequestRows";

    // `IPistolsRow`: a request's nested class, as both have it.
    private static string SharedNested(string model) => "I" + model;

    /// <summary>The interface of the two requests, or null where there is only one of them, they have nothing alike, or the aggregate has the name already.</summary>
    private sealed record SharedRequest(List<SharedType> Types, List<string> LeftOut)
    {
        /// <summary>What the request itself shares.</summary>
        public List<SharedMember> Members => Types[0].Members;
    }

    /// <summary>One interface: the request's (its model null), a row's or a group's.</summary>
    private sealed record SharedType(string? Model, string Of, List<SharedMember> Members);

    private sealed record SharedMember(FormField Create, FormField Update)
    {
        public string Property => Create.Property;
    }

    private static SharedRequest? SharedOf(OperatedAggregate aggregate, List<Operation> requested)
    {
        if (requested.Find(static o => o.Factory && string.Equals(o.Name, CreateName, StringComparison.Ordinal)) is not { } create ||
            requested.Find(static o => !o.Factory && string.Equals(o.Name, UpdateName, StringComparison.Ordinal)) is not { } update ||
            aggregate.TakenNames.Contains(SharedName, StringComparer.Ordinal))
        {
            return null;
        }

        var types = new List<SharedType> { new(null, aggregate.Name, []) };
        var leftOut = new List<string>();
        Share(RequestFields(create), RequestFields(update), types[0], "", types, leftOut);
        return types[0].Members.Count == 0 ? null : new SharedRequest(types, leftOut);
    }

    private static void Share(IEnumerable<FormField> create, IReadOnlyCollection<FormField> update, SharedType into, string path, List<SharedType> types, List<string> leftOut)
    {
        foreach (var one in create)
        {
            var other = update.FirstOrDefault(f => string.Equals(f.Property, one.Property, StringComparison.Ordinal));
            if (other is null)
            {
                continue;
            }

            var nested = (one.Rows, other.Rows, one.Group, other.Group) switch
            {
                ({ } a, { } b, _, _) when string.Equals(a.Model, b.Model, StringComparison.Ordinal) => (a.Model, Of: "One row of <c>" + one.Property + "</c>", Create: a.Members, Update: b.Members),
                (_, _, { } a, { } b) when string.Equals(a.Model, b.Model, StringComparison.Ordinal) && string.Equals(a.Type, b.Type, StringComparison.Ordinal) =>
                    (a.Model, "The members of <c>" + one.Property + "</c>", a.Members, b.Members),
                _ => ((string Model, string Of, EquatableArray<FormField> Create, EquatableArray<FormField> Update)?)null,
            };
            if (nested is { } type)
            {
                var shared = new SharedType(type.Model, type.Of, []);
                types.Add(shared);
                Share(type.Create, [.. type.Update], shared, path + one.Property + ".", types, leftOut);
            }
            else if (one.Rows is not null || other.Rows is not null || one.Group is not null || other.Group is not null ||
                     !string.Equals(PublicType(one), PublicType(other), StringComparison.Ordinal))
            {
                leftOut.Add("<c>" + path + one.Property + "</c>, which is <c>" + Escaped(PublicType(one)) + "</c> on create and <c>" + Escaped(PublicType(other)) + "</c> on update");
                continue;
            }

            into.Members.Add(new SharedMember(one, other));
        }
    }

    // The type a page sees: a number that may not be empty is held as its nullable twin behind a plain member.
    private static string PublicType(FormField field) =>
        field.Lifted ? field.PropertyType.Substring(0, field.PropertyType.Length - 1) : field.PropertyType;

    private static string Escaped(string type) => type.Replace("global::", "").Replace("<", "&lt;").Replace(">", "&gt;");

    // `public interface IRequest { string? ZipCode { get; set; } … interface IPistolsRow { … } }`, beside the two requests.
    private static void AppendShared(StringBuilder s, OperatedAggregate aggregate, SharedRequest shared)
    {
        s.Append("    /// <summary>What <c>").Append(aggregate.Name).Append(".CreateRequest</c> and <c>").Append(aggregate.Name)
            .Append(".UpdateRequest</c> both have, so that one method draws the fields of both: <c>Fields(").Append(aggregate.Name).Append('.').Append(SharedName)
            .AppendLine(" r) => [Ui.Field.Bind(() => r.…), …]</c>.</summary>");
        s.Append("    /// <remarks>Each form still goes by its own request: its rules, what it may not leave empty, its messages.");
        s.AppendLine(shared.LeftOut.Count == 0 ? "</remarks>" : " Left out, as the two differ: " + string.Join("; ", shared.LeftOut) + ".</remarks>");
        s.Append("    public interface ").AppendLine(SharedName);
        s.AppendLine("    {");
        AppendSharedMembers(s, "        ", shared.Members);
        foreach (var type in shared.Types.Skip(1))
        {
            s.Append("        /// <summary>").Append(type.Of).AppendLine(", of either request.</summary>");
            s.Append("        public interface ").AppendLine(SharedNested(type.Model!));
            s.AppendLine("        {");
            AppendSharedMembers(s, "            ", type.Members);
            s.AppendLine("        }");
            s.AppendLine();
        }

        s.AppendLine("    }");
        s.AppendLine();
    }

    private static void AppendSharedMembers(StringBuilder s, string indent, List<SharedMember> members)
    {
        foreach (var member in members)
        {
            var type = SharedTypeOf(member);
            s.Append(indent).Append("/// <summary>Its <c>").Append(member.Property).AppendLine("</c>.</summary>");
            s.Append(indent).Append(type ?? PublicType(member.Create)).Append(' ').Append(member.Property).AppendLine(type is null ? " { get; set; }" : " { get; }");
            s.AppendLine();
        }
    }

    // `IRequestRows<IRequest.IPistolsRow>`, `IRequest.IStartFields`; null for a member that is alike as it stands.
    private static string? SharedTypeOf(SharedMember member) => member.Create switch
    {
        { Rows: { } rows } => SharedRowsFqn + "<" + SharedFace(rows.Model) + ">",
        { Group: { } group } => SharedFace(group.Model),
        _ => null,
    };

    // `IRequest`, or a nested class's `IRequest.IPistolsRow`.
    private static string SharedFace(string? model) => model is null ? SharedName : SharedName + "." + SharedNested(model);

    /// <summary><c>, IRequest</c> or <c>, IRequest.IPistolsRow</c>, where <paramref name="model" /> of a request is shared.</summary>
    private static string SharedBase(SharedRequest? shared, string? model) =>
        shared?.Types.Exists(t => string.Equals(t.Model, model, StringComparison.Ordinal)) == true
            ? ", " + SharedFace(model)
            : "";

    // The members whose own type is a class of this request, handed out as what both have. The rest are the interface's as they stand.
    private static void AppendSharedFaces(StringBuilder s, string indent, SharedRequest? shared, string? model)
    {
        if (shared?.Types.Find(t => string.Equals(t.Model, model, StringComparison.Ordinal)) is not { } type)
        {
            return;
        }

        foreach (var member in type.Members)
        {
            if (SharedTypeOf(member) is not { } face)
            {
                continue;
            }

            s.Append(indent).Append(face).Append(' ').Append(SharedFace(model)).Append('.').Append(member.Property).Append(" => ");
            s.AppendLine(member.Create.Rows is { } rows
                ? "new " + SharedRowsOverFqn + "<" + rows.Model + ", " + SharedFace(rows.Model) + ">(" + member.Property + ");"
                : member.Property + ";");
            s.AppendLine();
        }
    }
}
