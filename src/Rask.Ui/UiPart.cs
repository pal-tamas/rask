namespace Rask;

/// <summary>One element of shadcn's: its tag, its <c>data-slot</c>, its class. Every step an element takes is there.</summary>
/// <remarks>A class at the call site wins over the part's own, whatever it says: <c>Ui.Button.Class("w-full")</c>.</remarks>
public abstract partial class UiPart : Element
{
    private protected virtual string? Slot => null;

    private protected virtual string? Look => null;

    private protected virtual string? PartRole => null;

    private protected virtual string? PartLabel => null;

    /// <summary>The <c>data-*</c> that says which variant it is, where shadcn's classes read one.</summary>
    private protected virtual (string Name, string Value)? Mark => null;

    /// <summary>What a part written by hand adds: marks and names only it knows.</summary>
    private protected virtual void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
    }

    /// <summary>The id it takes when the call site gives none.</summary>
    private protected virtual string? PartId => null;

    /// <inheritdoc />
    protected override string? ResolveClass() => (Look, Class) switch
    {
        (null, _) => Class,
        (_, null) => Look,
        var (look, own) => look + " " + own,
    };

    /// <inheritdoc />
    /// <remarks>Core writes id, data-*, role and aria-* in an order that is a contract: the part's own stand in for the walk.</remarks>
    protected override void WriteAttributes(StringBuilder sb)
    {
        var (id, role, data, aria) = (Id, Role, Data, Aria);
        Dictionary<string, string?> marks = new(StringComparer.Ordinal), names = new(StringComparer.Ordinal);
        if (Slot is { } slot)
        {
            marks["slot"] = slot;
        }

        if (Mark is var (name, value))
        {
            marks[name] = value;
        }

        if (PartLabel is { } label)
        {
            names["label"] = label;
        }

        Say(marks, names);
        foreach (var (key, said) in data ?? Pairs.None)
        {
            marks[key] = said;
        }

        foreach (var (key, said) in aria ?? Pairs.None)
        {
            names[key] = said;
        }

        try
        {
            (Id, Role, Data, Aria) = (id ?? PartId, role ?? PartRole, marks, names.Count == 0 ? null : names);
            base.WriteAttributes(sb);
        }
        finally
        {
            (Id, Role, Data, Aria) = (id, role, data, aria);
        }
    }
}
