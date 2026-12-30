namespace Rask;

/// <summary>One element of shadcn's: its tag, its <c>data-slot</c>, its class. Every step an element takes is there.</summary>
/// <remarks>A class at the call site wins over the part's own, whatever it says: <c>Ui.Button.Class("w-full")</c>.</remarks>
public abstract partial class UiPart : Element
{
    private protected virtual string? Slot => null;

    private protected virtual string? Look => null;

    private protected virtual string? PartRole => null;

    /// <summary>The <c>aria-*</c> it always says.</summary>
    private protected virtual (string Name, string? Value)[] Names => [];

    /// <summary>The <c>data-*</c> it always says, and the ones that say which variant it is, where shadcn's classes read one.</summary>
    private protected virtual (string Name, string? Value)[] Marks => [];

    /// <summary>What a part written by hand adds: marks and names only it knows.</summary>
    private protected virtual void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
    }

    /// <summary>The id it takes when the call site gives none.</summary>
    private protected virtual string? PartId => null;

    /// <summary>What it is laid out by, before what the call site says in <c>Style</c>.</summary>
    private protected virtual string? PartStyle => null;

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
        var (id, role, data, aria, style) = (Id, Role, Data, Aria, Style);
        Dictionary<string, string?> marks = new(StringComparer.Ordinal), names = new(StringComparer.Ordinal);
        if (Slot is { } slot)
        {
            marks["slot"] = slot;
        }

        foreach (var (name, value) in Marks.Where(static mark => mark.Name.Length > 0))
        {
            marks[name] = value;
        }

        foreach (var (name, value) in Names.Where(static name => name.Name.Length > 0))
        {
            names[name] = value;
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
            Style = (PartStyle, style) switch
            {
                (null, _) => style,
                (var laid, null) => laid,
                var (laid, said) => laid + ";" + said,
            };
            base.WriteAttributes(sb);
        }
        finally
        {
            (Id, Role, Data, Aria, Style) = (id, role, data, aria, style);
        }
    }
}
