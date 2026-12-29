using Rask.Wire;

namespace Rask.Core.Forms;

// Puts what a submit handler threw, or what a store's rules found before it, onto the form: each failure's
// message under the bound fields it names, the rest of its fields marked. A failure about no field on this
// form goes where the form's own messages are drawn, and when nothing draws those it is handed back to be
// said in a toast.
internal static class FieldFailurePlacement
{
    /// <summary>Places every failure of a refused save it can, and hands back those nothing on the form shows.</summary>
    internal static List<FieldFailure> Place(EditContext form, IReadOnlyList<FieldFailure> failures) =>
        [.. failures.Where(failure => !Place(form, failure))];

    /// <summary>The same for what a check found before the save, remembered against the field whose commit asked.</summary>
    internal static void Place(EditContext form, IReadOnlyList<FieldFailure> failures, FieldIdentifier checkedFor)
    {
        foreach (var failure in failures)
        {
            Place(form, failure, checkedFor);
        }
    }

    /// <summary>
    ///     What an entry's dry run said of the whole request as <paramref name="left" /> was left, remembered against it: said
    ///     under the fields the reader has been to, and held back from the others until they are left themselves or the form is
    ///     submitted.
    /// </summary>
    internal static void PlaceVisited(EditContext form, IReadOnlyList<FieldFailure> failures, FieldIdentifier left)
    {
        foreach (var failure in failures)
        {
            var named = Bound(form, failure.Fields ?? []);
            var marked = Bound(form, failure.Marked ?? []);
            var visited = Visited(form, named, left);
            var under = Array.FindAll(visited, field => !form.IsRefusedByItsOwnRule(field));
            if (under.Length == 0 && visited.Length > 0)
            {
                // Its own rule speaks for each of them already: one sentence a field, the first.
                continue;
            }

            var marks = Visited(form, marked, left);
            if (under.Length == 0 && marks.Length > 0)
            {
                // About a field nobody has been to, over one somebody has: said there, where the reader is.
                (under, marks) = ([Array.IndexOf(marks, left) >= 0 ? left : marks[0]], []);
            }

            if (under.Length == 0 && (named.Length > 0 || !IsOfTheWhole(form, failure)))
            {
                continue;
            }

            if (under.Length == 0 && form.ShowsFormMessages)
            {
                under = [form.FormSlot];
            }

            form.AddFailure(failure.Message, under, marks, left, waiting: [.. named, .. marked]);
        }
    }

    /// <summary>
    ///     What an entry's dry run said of a submit the form's own rules refuse already: under the fields those say nothing of,
    ///     one sentence a field, the first. What it refuses of the whole waits for a request that passes them.
    /// </summary>
    internal static void PlaceBeside(EditContext form, IReadOnlyList<FieldFailure> failures)
    {
        var said = form.FieldsWithMessages().ToHashSet();
        foreach (var failure in failures)
        {
            var named = Bound(form, failure.Fields ?? []);
            if (Array.FindAll(named, field => !said.Contains(field)) is { Length: > 0 } under)
            {
                var marked = Bound(form, failure.Marked ?? []);
                form.AddFailure(failure.Message, under, marked, waiting: named);
                said.UnionWith(under);
            }
        }
    }

    private static FieldIdentifier[] Visited(EditContext form, FieldIdentifier[] fields, FieldIdentifier left) =>
        Array.FindAll(fields, field => field.Equals(left) || form.IsTouched(field));

    // Whether a failure no control on the form can show is the form's own to say as a field is left: it names nothing, or
    // something that is no member of the model, or a member the reader has been to a part of — `Lines`, a quantity of whose
    // rows was typed. One that names a member of the model nobody has been to waits for the submit, as its field would.
    private static bool IsOfTheWhole(EditContext form, FieldFailure failure) =>
        failure.Fields is not { Count: > 0 } paths
        || paths.Any(path => MemberAt(form, path) is null || form.IsTouchedWithin(path));

    private static bool Place(EditContext form, FieldFailure failure, FieldIdentifier? checkedFor = null)
    {
        var under = Bound(form, failure.Fields ?? []);
        var marked = Bound(form, failure.Marked ?? []);
        if (under.Length == 0 && form.ShowsFormMessages)
        {
            under = [form.FormSlot];
        }

        form.AddFailure(failure.Message, under, marked, checkedFor);
        return under.Length > 0;
    }

    // A path is resolved against the model as it is now, so `Lines[2].ValidFrom` is the row at that index.
    private static FieldIdentifier[] Bound(EditContext form, IReadOnlyList<string> paths)
    {
        List<FieldIdentifier>? fields = null;
        foreach (var path in paths)
        {
            if (BoundAt(form, path) is { } field)
            {
                (fields ??= []).Add(field);
            }
        }

        return fields?.ToArray() ?? [];
    }

    // An entry's request names its member as the entry's parameter (`amount`) or its property (`Amount`): matched case aside.
    private static FieldIdentifier? BoundAt(EditContext form, string path) =>
        MemberAt(form, path) is { } field && form.IsBound(field) ? field : null;

    // One of a list of values — `Pistols[1]`, an id of no row an entry was handed, or `Pistols[1].Pistol`, the row a save made
    // of it — is the list's field, which one control holds.
    private static FieldIdentifier? MemberAt(EditContext form, string path) =>
        ModelGraphWalker.Resolve(form.Model, ListOfValues(form.Model, path) ?? path, ignoreCase: form.Model is IUnsetMembers) is var (owner, property)
            ? new FieldIdentifier(owner, property)
            : null;

    private static string? ListOfValues(object model, string path)
    {
        for (var at = path.IndexOf('[', StringComparison.Ordinal); at > 0; at = path.IndexOf('[', at + 1))
        {
            var list = path[..at];
            if (ModelGraphWalker.Resolve(model, list, ignoreCase: model is IUnsetMembers) is var (owner, property)
                && ModelGraphWalker.HoldsValues(owner, property))
            {
                return list;
            }
        }

        return null;
    }
}
