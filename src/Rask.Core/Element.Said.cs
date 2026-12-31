namespace Rask.Core;

public abstract partial class Element
{
    // What another element was told, told this one (ComponentPropsSteps.With). By steps, never by property: what no step said of an element is taken
    // off it as its chain ends.
    protected internal virtual void TakeSaid(Element said)
    {
        ArgumentNullException.ThrowIfNull(said);
        BuilderRuntime.ForgetUnsaid(this);
        if (said.Id is { } id)
        {
            this.Id(id);
        }

        if (Class is null && said.Class is { } own)
        {
            this.Class(own);
        }

        if (said.Style is { } style)
        {
            this.Style(style);
        }

        if (said.Title is { } title)
        {
            this.Title(title);
        }

        if (said.Data is { } data)
        {
            this.Data(Over(Data, data));
        }

        if (said.Hidden is { } hidden)
        {
            this.Hidden(hidden);
        }

        if (said.Inert is { } inert)
        {
            this.Inert(inert);
        }

        if (said.Draggable is { } draggable)
        {
            this.Draggable(draggable);
        }

        if (said._domEvents is { } heard)
        {
            foreach (var slot in heard)
            {
                if (slot.Handler is null)
                {
                    break;
                }

                SetHandler(slot.Event, slot.Handler);
            }

            BuilderRuntime.MarkCallbacks(this);
        }

        if (said.HasLiveStateInternal)
        {
            TakeRare(said);
        }
    }

    // What few elements are told: it hangs off a side object, and is asked for only where there is one.
    private void TakeRare(Element said)
    {
        if (said.Role is { } role)
        {
            this.Role(role);
        }

        if (said.TabIndex is { } stop)
        {
            this.TabIndex(stop);
        }

        if (said.Aria is { } names)
        {
            this.Aria(Over(Aria, names));
        }

        if (said.Attributes is { } others)
        {
            this.Attributes(Over(Attributes, others));
        }

        if (said.Ref is { } handle)
        {
            this.Ref(handle);
        }

        if (said.GlobalAttrsInternal is not { } globals)
        {
            return;
        }

        if (globals.Lang is { } lang)
        {
            this.Lang(lang);
        }

        if (globals.Dir is { } dir)
        {
            this.Dir(dir);
        }

        if (globals.Popover is { } popover)
        {
            this.Popover(popover);
        }

        if (globals.ContentEditable is { } editable)
        {
            this.ContentEditable(editable);
        }

        if (globals.Spellcheck is { } spellcheck)
        {
            this.Spellcheck(spellcheck);
        }

        if (globals.Translate is { } translate)
        {
            this.Translate(translate);
        }

        if (globals.Confirm is { } ask)
        {
            Ask(ask);
        }

        globals.Aria?.SayTo(this);
    }

    private static IReadOnlyDictionary<string, string?> Over(IReadOnlyDictionary<string, string?>? under, IReadOnlyDictionary<string, string?> over)
    {
        if (under is null)
        {
            return over;
        }

        var all = new (string Name, string? Value)[under.Count + over.Count];
        var count = 0;
        foreach (var (name, value) in under)
        {
            if (!over.ContainsKey(name))
            {
                all[count++] = (name, value);
            }
        }

        foreach (var (name, value) in over)
        {
            all[count++] = (name, value);
        }

        return new AttrBag(all.AsSpan(0, count));
    }
}
