using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Rask.Core.Live;
using Rask.Core.Messaging;
using Rask.Values;

namespace Rask.Core.Forms;

// A submit refused because the aggregate was saved since the form was filled. The fields are read again: when they are what
// the form was filled with, nothing the reader saw has changed and it is submitted once more at the version stored now; when
// one is not, the reader is told, keeps what they typed, and their next submit is checked against what is stored now — as an
// entry a page's event calls with no version is (Rask.Data's ShownWrites).
//
// The refused submit left nothing behind: an entry is one transaction, rolled back, its events never published.
public sealed partial class OperationForm<TInput>
{
    // A row written all the time is told to the reader after this many, rather than raced for ever.
    private const int MostResubmits = 3;

    // What the form was last read as, before what it starts with was set on it and the reader typed into it. A value set over
    // one that is stored must not hide that the stored one changed, and one the form cannot read must never be taken for it.
    private StoredFields? _filled;

    private async Task<object?> Submitted(TInput input)
    {
        var resubmits = 0;
        while (true)
        {
            try
            {
                return await _submit(input, CancellationToken).ConfigureAwait(false);
            }
            catch (Stale stale) when (!stale.Reread && ReferenceEquals(input, _input))
            {
                if (input is not IStoredFields form || _filled is not { } filled)
                {
                    throw;
                }

                await CatchUp(form, filled, stale, mayResubmit: resubmits < MostResubmits).ConfigureAwait(false);
                resubmits++;
            }
        }
    }

    // Moves the form on to the version stored now. Returns when it may be submitted again unasked, and throws what the
    // reader is told otherwise.
    private async Task CatchUp(IStoredFields form, StoredFields filled, Stale stale, bool mayResubmit)
    {
        var fresh = await _load(CancellationToken).ConfigureAwait(false);
        if (fresh is not IStoredFields stored || StoredFields.Of(fresh) is not { } now)
        {
            ReadAgain(current: null);
            throw ChangedMeanwhile.Deleted(_identity, stale);
        }

        if (stored.Version == form.Version)
        {
            // Another aggregate the operation writes was refused, not the form's own.
            ExceptionDispatchInfo.Throw(stale);
        }

        form.Version = stored.Version;
        if (mayResubmit && StandsAs(form, filled, now))
        {
            return;
        }

        _filled = now;
        ReadAgain(stored.Version);
        throw ChangedMeanwhile.Reread(stale);
    }

    // Whether the reader would lose nothing they have not seen: every value read is stored as it was, and every value that
    // cannot be read back is as the form found it — one the page started or the reader typed may stand over another.
    private static bool StandsAs(IStoredFields form, StoredFields filled, StoredFields now) =>
        now.ShowsAs(filled) && filled.GivesAs(StoredFields.Of(form)!);

    // A delete beside the form is judged by its fields, as its own save is; told, the next save is not told the same again.
    ShownPlace? IShownForm.Over(Type aggregate, object key)
    {
        if (_input is not IStoredFields form || _filled is not { } filled || !Equals(_identity, key)
            || typeof(TInput).GetCustomAttribute<FormOverAttribute>()?.Aggregate != aggregate)
        {
            return null;
        }

        IStoredFields? stored = null;
        return new ShownPlace(form.Version, async (_, _) =>
        {
            stored = await _load(CancellationToken).ConfigureAwait(false) as IStoredFields;
            return StoredFields.Of(stored) is { } now && StandsAs(form, filled, now);
        })
        {
            MovesOn = () =>
            {
                if (stored is not null && ReferenceEquals(form, _input))
                {
                    form.Version = stored.Version;
                    _filled = StoredFields.Of(stored);
                }
            },
        };
    }

    // The page around the form reads the aggregate again, and the form is among what the reader may reload.
    private void ReadAgain(RowVersion? current)
    {
        if (_identity is not { } key || typeof(TInput).GetCustomAttribute<FormOverAttribute>() is not { Aggregate: var aggregate })
        {
            return;
        }

        if (current is { } version)
        {
            ShownVersions.Note(this, new ShownNote(aggregate, key, version, Stopwatch.GetTimestamp()));
        }

        ShownVersions.Of(this).Refused(this, aggregate, key, current);
    }
}
