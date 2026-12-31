using System.ComponentModel;

namespace Rask.Core;

public abstract partial class Component
{
    /// <summary>What the steps this component writes by hand have said; null where it has none. Generated.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    protected virtual HandSteps? HandSteps => null;

    /// <summary>Reads the fields the handwritten steps write, a base's first. Generated.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    protected virtual object?[] ReadHandSteps() => [];

    /// <summary>Writes them back, and says how many were a base's. Generated.</summary>
    /// <param name="said">What <see cref="ReadHandSteps" /> read.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    protected virtual int WriteHandSteps(object?[] said) => 0;

    // As the chain that builds it begins: a step it leaves out this time is gone, as a property it doesn't name is.
    internal void HandStepsBeganInternal()
    {
        if (HandSteps is not { } steps)
        {
            return;
        }

        steps.Began(ReadHandSteps());
        WriteHandSteps(steps.First!);
    }

    // A key keeps another instance: what this render's chain said here goes there, over what the last one said there. What this one had been
    // told before goes back, since it may be a sibling's.
    internal void CarryHandStepsInternal(Component kept)
    {
        if (HandSteps is not { } steps)
        {
            return;
        }

        kept.HandStepsBeganInternal();
        kept.WriteHandSteps(ReadHandSteps());
        WriteHandSteps(steps.Last);
    }

    // The chain has ended. What it says otherwise than the last one is drawn.
    internal void HandStepsEndedInternal()
    {
        if (HandSteps is not { } steps)
        {
            return;
        }

        var now = ReadHandSteps();
        for (var i = 0; i < now.Length; i++)
        {
            if (!Equals(now[i], steps.Last[i]))
            {
                MarkEntryPropsChangedInternal();
                return;
            }
        }
    }
}
