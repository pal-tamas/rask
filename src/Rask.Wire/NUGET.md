<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Wire

The primitives Rask's generated wire codecs are written against: reflection-free `Utf8JsonReader`/`Utf8JsonWriter` helpers with one well-worded error per shape mismatch, plus the file carriers a message uses in each direction (`RemoteFile` up, `FileDownload` down). Shared by the [OffThread] codec and the accounts battery so both read the same wire without either depending on the other. Also home to the unit literals every Rask app reads without an import — `3.Seconds`, `50.Megabytes`, `3.Days.Ago`. No reflection, no assembly scanning: publishes clean under the WASM/AOT trimmer.

A refusal is how the app says no: the reader is told why in one sentence, and nothing is saved. It is an answer, not a fault, so no page has to catch it.

```csharp
public sealed partial class Period : Aggregate<PeriodId>
{
    public bool Closed { get; private set; }
    public DateOnly FirstDay { get; private set; }
    public DateOnly LastDay { get; private set; }

    public void SetDays(DateOnly firstDay, DateOnly lastDay)
    {
        Conflict.When(Closed, "A closed period keeps its days.");
        UnprocessableContent.When(lastDay < firstDay, () => lastDay, "The last day is before the first.");
        (FirstDay, LastDay) = (firstDay, lastDay);
    }
}
```

Several things wrong at once are a list of `Problem`s: `UnprocessableContent.When(problems)` says each under its field. And a refusal with a class of its own:

```csharp
public sealed class AlreadyClosed(DateOnly on) : Conflict
{
    public override string Sentence => $"This was closed on {on:d}.";
}
```

One line refuses, and the method goes on when the condition does not hold.

## Which one

| Refusal | When, and what an endpoint answers |
|---|---|
| `Conflict` | it cannot be done as things stand: 409 |
| `UnprocessableContent` | something entered is wrong, each under its field: 422 |
| `NotFound` | it is not there: 404 |
| `Forbidden` | this user may not: 403 |

## Where the sentence shows

| The request came from | The reader sees it |
|---|---|
| a form | under the field it names, or above the form |
| a button | in a toast |
| an endpoint | in the problem's `detail` |
| a job | on the dashboard; it is not tried again |

Give a refusal a class of its own when a caller catches it, or when its sentence says a value. Rask's own are `Stale`, a save over a newer one, and `InUse`, a delete of what something still needs.

## The common mistake

Refusing what no reader can do anything about. A state the code should never reach is a bug: throw `UnreachableException`, so it is logged as one.

## `Conflict`

| | |
|---|---|
| `.Sentence` | Why it cannot be done, written for the person who asked. |

More guides of this package:

- [Archiving](https://rask.sh/docs/archiving/)
- [The current user](https://rask.sh/docs/current/)
- [Time](https://rask.sh/docs/time/)

## Install

```sh
dotnet add package Rask.Wire
```

The whole guide: https://rask.sh/docs/refusals/
