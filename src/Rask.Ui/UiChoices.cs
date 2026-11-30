using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Rask.Core.Globalization;
using static Rask.Markup;

namespace Rask;

/// <summary>
///     What <c>.Choices(…)</c> makes of the rows it is handed, for <see cref="UiSelect{T}" /> and
///     <see cref="UiPillbox{T}" /> alike: options in the reader's alphabet, a search that answers with them, the
///     placeholder from the catalog, and whether nothing chosen is an answer.
/// </summary>
internal static class UiChoices
{
    // Reading a reference type's `?` is reflection that is not thread-safe (NullabilityInfoContext), so it is asked
    // once a member, under a lock.
    private static readonly NullabilityInfoContext Nullability = new();

    private static readonly ConcurrentDictionary<MemberInfo, bool> Annotated = new();

    // A pillbox row's detail: after the words, in the ink of a select option's description.
    private const string PillDetail = "ms-2 text-zinc-500 dark:text-white/70";

    /// <summary>What a select or pillbox given choices shows while nothing is chosen, unless the page says.</summary>
    internal static string Placeholder => RaskStrings.Get(RaskString.SelectChoose, "Choose...");

    /// <summary>What a select or pillbox whose empty answer is every row shows while nothing is chosen, unless the page says.</summary>
    internal static string All => RaskStrings.Get(RaskString.SelectAll, "All");

    /// <summary>
    ///     The catalog's words while nothing is picked, where the page gives none: "All" for a filter whose empty answer
    ///     is every row, "Choose..." for a control of rows, nothing for one of options written as children.
    /// </summary>
    /// <param name="noneMeansAll">What <c>.NoneMeansAll()</c> said.</param>
    /// <param name="ofRows">Whether <c>.Choices(…)</c> handed the control its rows.</param>
    internal static string? Unpicked(bool? noneMeansAll, bool ofRows)
    {
        if (noneMeansAll == true)
        {
            return All;
        }

        return ofRows ? Placeholder : null;
    }

    /// <summary>Why <c>.NoneMeansAll()</c> refused a select of a value that cannot be nothing.</summary>
    internal const string NoneMeansAllNeedsNothing =
        "NoneMeansAll() needs a member that can hold nothing: bind an int? or a collection.";

    /// <summary>The rows <c>.Leading(…)</c> handed over, as the choices' own type: none without one.</summary>
    /// <param name="leading">What <see cref="UiChoosing.Leading" /> holds.</param>
    /// <exception cref="InvalidOperationException">The leading rows hold another type of value than the choices.</exception>
    internal static Ui.Choice<T>[] Lead<T>(object? leading) => leading switch
    {
        null => [],
        Ui.Choice<T>[] rows => rows,
        _ => throw new InvalidOperationException(
            $"The rows .Leading(…) pins are {leading.GetType().Name}, and the choices hold a {typeof(T).Name}: hand it rows of the "
            + $"choices' own type, new Ui.Choice<{typeof(T).Name}>(…)."),
    };

    /// <summary>
    ///     The rows, held whole, as the options the select draws in the reader's alphabet, after the leading rows, which
    ///     every search keeps.
    /// </summary>
    /// <param name="choices">The rows, in any order.</param>
    /// <param name="lead">The rows <c>.Leading(…)</c> pins before them, in their own order.</param>
    /// <param name="mayBeEmpty">Whether choosing nothing is an answer.</param>
    /// <param name="before">What the last render's <c>.Choices(…)</c> made, to compare with.</param>
    /// <param name="changed">Whether the options are not the ones <paramref name="before" /> drew.</param>
    /// <param name="pills">True for a pillbox's rows, whose detail follows the words.</param>
    internal static UiChosen Held<T>(
        IEnumerable<Ui.Choice<T>> choices, Ui.Choice<T>[] lead, bool mayBeEmpty, UiChosen? before, out bool changed, bool pills = false)
    {
        var sorted = Sorted(choices, TextOrder.Current);
        changed = before is null || before.MayBeEmpty != mayBeEmpty
            || before.Said is not Listed<T> last || !Same(last.Lead, lead) || !Same(last.Sorted, sorted);

        return new UiChosen(new Listed<T>(lead, sorted), [.. Pinned(lead, pills), .. Options(sorted, pills)], null, mayBeEmpty);
    }

    /// <summary>
    ///     A search that puts what is typed to <paramref name="find" /> and answers with its rows in the reader's
    ///     alphabet, and the rows the value holds, drawn before the first answer.
    /// </summary>
    /// <param name="find">The rows for what was typed.</param>
    /// <param name="held">The rows the value holds when the page is drawn.</param>
    /// <param name="lead">The rows <c>.Leading(…)</c> pins before every answer, whatever was typed.</param>
    /// <param name="mayBeEmpty">Whether choosing nothing is an answer.</param>
    /// <param name="before">What the last render's <c>.Choices(…)</c> made, to compare with.</param>
    /// <param name="changed">Whether the search or the held rows are not the ones <paramref name="before" /> had.</param>
    /// <param name="pills">True for a pillbox's rows, whose detail follows the words.</param>
    internal static UiChosen Asked<T>(
        Func<string, Task<IReadOnlyList<Ui.Choice<T>>>> find, IEnumerable<Ui.Choice<T>> held, Ui.Choice<T>[] lead, bool mayBeEmpty,
        UiChosen? before, out bool changed, bool pills = false)
    {
        ArgumentNullException.ThrowIfNull(find);

        // Taken while the page is drawn: the answer comes after the render, where no culture is the page's.
        var order = TextOrder.Current;
        var shown = Sorted(held, order);
        changed = before is null || before.MayBeEmpty != mayBeEmpty
            || before.Said is not Search<T> last || !last.Find.Equals(find) || !Same(last.Held, shown) || !Same(last.Lead, lead);

        // The same search as the last render's while nothing it closes over has changed: a select asks a search it has
        // not asked yet again, and this one would be new every render.
        var asking = !changed && before!.Find is { } same
            ? same
            : new Fn<string, Task<IEnumerable<Component?>>>(async typed =>
                [.. Pinned(lead, pills), .. Options(Sorted(await find(typed) ?? [], order), pills)]);

        return new UiChosen(new Search<T>(find, shown, lead), [.. Pinned(lead, pills), .. Options(shown, pills)], asking, mayBeEmpty);
    }

    /// <summary>
    ///     A search that pages: what is typed goes to <paramref name="find" /> with the first page, and the next page is
    ///     asked for as the reader scrolls near the end of the rows found so far — or, for a source that says how many rows it
    ///     has (<see cref="Ui.ChoiceRows{T}" />), every row up to where the reader scrolled, in one question. Each page is in the order
    ///     <paramref name="find" /> answers it — a page after the last continues its order, so no page is sorted on its own —
    ///     and the rows the value holds are drawn before the first answer, in the reader's alphabet.
    /// </summary>
    /// <remarks>
    ///     The leading rows stand before the first page of every answer and are never asked for: the first page is asked
    ///     for as many fewer rows, so a full one still fills the list's first <see cref="UiListWindow.Page" />, and the
    ///     pages after it skip the rows found, the leading ones not counted.
    /// </remarks>
    /// <param name="find">The page of rows for what was typed.</param>
    /// <param name="held">The rows the value holds when the page is drawn.</param>
    /// <param name="lead">The rows <c>.Leading(…)</c> pins before every answer, whatever was typed.</param>
    /// <param name="mayBeEmpty">Whether choosing nothing is an answer.</param>
    /// <param name="before">What the last render's <c>.Choices(…)</c> made, to compare with.</param>
    /// <param name="changed">Whether the search or the held rows are not the ones <paramref name="before" /> had.</param>
    /// <param name="pills">True for a pillbox's rows, whose detail follows the words.</param>
    internal static UiChosen Paged<T>(
        Func<string, Ui.ChoicePage, Task<IReadOnlyList<Ui.Choice<T>>>> find, IEnumerable<Ui.Choice<T>> held, Ui.Choice<T>[] lead, bool mayBeEmpty,
        UiChosen? before, out bool changed, bool pills = false)
    {
        ArgumentNullException.ThrowIfNull(find);

        var shown = Sorted(held, TextOrder.Current);
        changed = before is null || before.MayBeEmpty != mayBeEmpty
            || before.Said is not Pages<T> last || !last.Find.Equals(find) || !Same(last.Held, shown) || !Same(last.Lead, lead);
        Component?[] rows = [.. Pinned(lead, pills), .. Options(shown, pills)];
        if (!changed && before!.Find is { } same && before.Next is { } next)
        {
            return new UiChosen(new Pages<T>(find, shown, lead), rows, same, mayBeEmpty, next);
        }

        var pinned = lead.Length;
        Func<string, int, int, Task<IEnumerable<Component?>>> page = async (typed, skip, take) =>
        {
            var asked = new Ui.ChoicePage(skip - pinned, take);
            var answered = await find(typed, asked) ?? [];
            return UiPageAnswer.Of(Options([.. answered], pills), answered, asked.Skip);
        };
        var first = new Ui.ChoicePage(0, Math.Max(1, UiListWindow.Page - pinned));
        Fn<string, Task<IEnumerable<Component?>>> firstPage = new(async typed =>
        {
            var answered = await find(typed, first) ?? [];
            return UiPageAnswer.Of([.. Pinned(lead, pills), .. Options([.. answered], pills)], answered, 0);
        });

        return new UiChosen(new Pages<T>(find, shown, lead), rows, firstPage, mayBeEmpty, page);
    }

    /// <summary>The paging search <paramref name="before" /> asked; null when it asked none.</summary>
    /// <param name="before">What the last render's <c>.Choices(…)</c> made.</param>
    internal static Func<string, Ui.ChoicePage, Task<IReadOnlyList<Ui.Choice<T>>>>? PagedBy<T>(UiChosen? before) =>
        (before?.Said as Pages<T>)?.Find;

    // A stable sort: rows of the same words stay in the order they came in.
    private static Ui.Choice<T>[] Sorted<T>(IEnumerable<Ui.Choice<T>> choices, StringComparer order)
    {
        ArgumentNullException.ThrowIfNull(choices);
        return [.. choices.OrderBy(choice => choice.Name, order)];
    }

    // The option a row is: keyed by its value in its own list, its detail searched too. A select draws the detail as the
    // option's line under its words; a pillbox's row has none (Flux's pillbox option takes no description), so there it
    // is a muted word after them, in the description's ink, and the pill says the words alone.
    private static Component Option<T>(Ui.Choice<T> choice, bool pills, bool pinned = false)
    {
        var option = Ui.SelectOption.Key(choice.Value).Value(choice.Value).Keywords(choice.Detail).FilteredWhen(pinned ? false : null);
        if (!pills || choice.Detail is not { } detail)
        {
            return option.Description(choice.Detail)[choice.Name];
        }

        return option.SelectedLabel(choice.Name)[Span[choice.Name], Span.Class(PillDetail)[detail]];
    }

    private static Component?[] Options<T>(Ui.Choice<T>[] sorted, bool pills) => [.. sorted.Select(choice => Option(choice, pills))];

    // The leading rows: options like any other, in their own order, but ones a search never hides (`filterable`).
    private static Component?[] Pinned<T>(Ui.Choice<T>[] lead, bool pills) =>
        [.. lead.Select(choice => Option(choice, pills, pinned: true))];

    private static bool Same<T>(Ui.Choice<T>[]? before, Ui.Choice<T>[] now) =>
        before is not null && before.AsSpan().SequenceEqual(now);

    /// <summary>
    ///     Whether choosing nothing is an answer for a select of <paramref name="type" /> bound with
    ///     <paramref name="bound" />: its member may hold nothing (<c>int?</c>, <c>string?</c>) and the model does not
    ///     require it — the question <c>aria-required</c> asks. A select the page holds the value of
    ///     (<c>Value</c>) asks its type alone.
    /// </summary>
    internal static bool MayBeEmpty(LambdaExpression? bound, Type type)
    {
        if (Nullable.GetUnderlyingType(type) is null && type.IsValueType)
        {
            return false;
        }

        if (bound is null)
        {
            return true;
        }

        if (UiRequired.Is(bound))
        {
            return false;
        }

        return Nullable.GetUnderlyingType(type) is not null || (Member(bound) is { } member && IsAnnotated(member));
    }

    /// <summary>
    ///     Whether the select can hold no value at all — an <c>int?</c>, a <c>string?</c> member, or a reference the page
    ///     holds — whether or not the model requires one. A member it cannot read is given the benefit of the doubt.
    /// </summary>
    internal static bool MayHoldNothing(LambdaExpression? bound, Type type)
    {
        if (Nullable.GetUnderlyingType(type) is not null)
        {
            return true;
        }

        if (type.IsValueType)
        {
            return false;
        }

        return bound is null || Member(bound) is not { } member || IsAnnotated(member);
    }

    private static MemberInfo? Member(LambdaExpression bound) => bound.Body switch
    {
        MemberExpression { Member: PropertyInfo or FieldInfo } member => member.Member,
        UnaryExpression { NodeType: ExpressionType.Convert, Operand: MemberExpression { Member: PropertyInfo or FieldInfo } member } => member.Member,
        _ => null,
    };

    // A `string?` member. Unknown — a model compiled without nullable annotations, or an app trimmed of them — is
    // read as not nullable, as the binding reads it.
    private static bool IsAnnotated(MemberInfo member) =>
        Annotated.GetOrAdd(member, static m =>
        {
            lock (Nullability)
            {
                try
                {
                    var info = m is PropertyInfo property ? Nullability.Create(property) : Nullability.Create((FieldInfo)m);
                    return info.WriteState == NullabilityState.Nullable;
                }
                catch (InvalidOperationException)
                {
                    return false;
                }
            }
        });
}

// What a `.Choices(…)` of rows held whole was handed, its rows sorted, for the next render to compare with.
file sealed record Listed<T>(Ui.Choice<T>[] Lead, Ui.Choice<T>[] Sorted);

// What a searching `.Choices(…)` was handed, for the next render to compare with.
file sealed record Search<T>(Func<string, Task<IReadOnlyList<Ui.Choice<T>>>> Find, Ui.Choice<T>[] Held, Ui.Choice<T>[] Lead);

// What a paging `.Choices(…)` was handed, for the next render to compare with.
file sealed record Pages<T>(Func<string, Ui.ChoicePage, Task<IReadOnlyList<Ui.Choice<T>>>> Find, Ui.Choice<T>[] Held, Ui.Choice<T>[] Lead);
