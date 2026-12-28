using System.Reflection;
using Rask.Core.Forms;
using Rask.Core.Messaging;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

#pragma warning disable RASK014 // the test owns the roots it renders; there is no parent to build them

namespace Rask.Core.Tests.Forms;

using static Rask.Markup;

/// <summary>
///     A form over an operation whose aggregate was saved since the form was filled: the fields are read again and it is
///     submitted once more when none of them changed; the reader is told, and keeps what they typed, when one did.
/// </summary>
public partial class OperationFormStaleTests
{
    private const string Changed = "Someone changed this meanwhile. We reloaded it — review it and try again.";
    private const string Deleted = "Someone deleted this meanwhile.";
    private const string Saved = "Trailer saved.";

    [Fact]
    public async Task Nothing_the_form_shows_changed_so_the_submit_is_made_again_and_saved_once()
    {
        var store = new Store("Trailer 7");
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store));
        store.Version++;

        await page.On("#name").Change("Mine");
        await page.On("form").Submit();

        Assert.Equal(("Mine", 1, 2), (store.Name, store.Saves, store.Submits));
        toasts.Shown(Saved).Once();
        toasts.Shown(Changed).Never();
    }

    [Fact]
    public async Task A_field_somebody_else_saved_is_kept_and_so_is_what_was_typed_until_the_second_press_saves_it()
    {
        var store = new Store("Trailer 7");
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store));
        store.SaveElsewhere("Theirs");

        await page.On("#name").Change("Mine");
        await page.On("form").Submit();
        var (stored, typed, saves) = (store.Name, page.Find("#name").Attribute("value"), store.Saves);
        await page.On("form").Submit();

        Assert.Equal(("Theirs", "Mine", 0), (stored, typed, saves));
        Assert.Equal(("Mine", 1), (store.Name, store.Saves));
        toasts.Shown(Changed).Once();
        toasts.Shown(Saved).Once();
    }

    [Fact]
    public async Task The_toasts_Reload_shows_what_is_stored_now_in_place_of_what_was_typed()
    {
        var store = new Store("Trailer 7");
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store));
        store.SaveElsewhere("Theirs");
        await page.On("#name").Change("Mine");
        await page.On("form").Submit();

        await LastToast(toasts).Action!.Run.Invoke();
        page.Render();

        Assert.Equal("Theirs", page.Find("#name").Attribute("value"));
        Assert.Equal(("Theirs", 0), (store.Name, store.Saves));
    }

    [Fact]
    public async Task On_a_page_that_draws_no_toasts_the_form_says_it_in_its_own_messages_and_the_next_press_saves()
    {
        var store = new Store("Trailer 7");
        var page = Rendered.Render(new Host(store) { Summary = true });
        store.SaveElsewhere("Theirs");

        await page.On("#name").Change("Mine");
        await page.On("form").Submit();
        var said = page.Html;
        await page.On("form").Submit();

        Assert.Contains("Someone changed this meanwhile.", said, StringComparison.Ordinal);
        Assert.Equal(("Mine", 1), (store.Name, store.Saves));
        Assert.DoesNotContain("Someone changed this meanwhile.", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_somebody_else_saved_is_told_even_when_the_reader_typed_the_same()
    {
        var store = new Store("Trailer 7");
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store));
        store.SaveElsewhere("Mine");

        await page.On("#name").Change("Mine");
        await page.On("form").Submit();

        Assert.Equal(0, store.Saves);
        toasts.Shown(Changed).Once();
    }

    [Fact]
    public async Task A_row_saved_again_after_the_reader_was_told_is_told_again()
    {
        var store = new Store("Trailer 7");
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store));
        store.SaveElsewhere("Theirs");
        await page.On("#name").Change("Mine");
        await page.On("form").Submit();

        store.SaveElsewhere("Theirs, again");
        await page.On("form").Submit();

        Assert.Equal(("Theirs, again", 0), (store.Name, store.Saves));
        Assert.Equal(2, toasts.Shown(Changed).Count);
    }

    [Fact]
    public async Task A_row_written_all_the_time_is_told_after_a_few_tries_and_keeps_what_was_typed()
    {
        var store = new Store("Trailer 7") { WrittenBeforeEachSubmit = true };
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store));

        await page.On("#name").Change("Mine");
        await page.On("form").Submit();
        var tries = store.Submits;
        store.WrittenBeforeEachSubmit = false;
        await page.On("form").Submit();

        Assert.Equal(4, tries);
        Assert.Equal(("Mine", 1), (store.Name, store.Saves));
        toasts.Shown(Changed).Once();
    }

    [Fact]
    public async Task A_row_deleted_meanwhile_is_told_in_its_own_sentence_with_nothing_tried_again()
    {
        var store = new Store("Trailer 7");
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store));
        store.Version++;
        store.Deleted = true;

        await page.On("#name").Change("Mine");
        await page.On("form").Submit();

        Assert.Equal((0, 1), (store.Saves, store.Submits));
        Assert.Equal("Mine", page.Find("#name").Attribute("value"));
        toasts.Shown(Deleted).Once();
        toasts.Shown(Changed).Never();
    }

    [Fact]
    public async Task A_refusal_over_another_aggregate_the_operation_writes_is_said_as_it_is()
    {
        var store = new Store("Trailer 7") { RefusesAnother = true };
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store));

        await page.On("form").Submit();

        Assert.Equal((0, 1), (store.Saves, store.Submits));
        toasts.Shown(Store.StaleSentence).Once();
    }

    [Fact]
    public async Task A_secret_typed_over_a_row_that_moved_on_is_told_as_the_form_cannot_see_whether_it_changed()
    {
        var store = new Store("Trailer 7");
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store));
        store.Version++;

        await page.On("#pin").Change("1234");
        await page.On("form").Submit();
        var saves = store.Saves;
        await page.On("form").Submit();

        Assert.Equal((0, 1), (saves, store.Saves));
        toasts.Shown(Changed).Once();
    }

    [Fact]
    public async Task What_the_form_starts_with_is_no_change_of_what_is_stored()
    {
        var store = new Store("Trailer 7");
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store) { Start = static m => m.Name += " (spare)" });
        store.Version++;

        await page.On("form").Submit();

        Assert.Equal(("Trailer 7 (spare)", 1), (store.Name, store.Saves));
        toasts.Shown(Changed).Never();
    }

    [Fact]
    public async Task What_the_form_starts_a_field_it_cannot_read_with_is_told_over_a_row_that_moved_on_and_saved_by_the_second_press()
    {
        var store = new Store("Trailer 7");
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store) { Start = static m => m.Pin = "1234" });
        store.Version++;

        await page.On("form").Submit();
        var saves = store.Saves;
        await page.On("form").Submit();

        Assert.Equal((0, 1), (saves, store.Saves));
        toasts.Shown(Changed).Once();
    }

    [Fact]
    public async Task What_the_form_starts_a_field_with_hides_no_save_somebody_else_made_of_it()
    {
        var store = new Store("Trailer 7");
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store) { Start = static m => m.Name = "Mine" });
        store.SaveElsewhere("Theirs");

        await page.On("form").Submit();
        var stored = store.Name;
        await page.On("form").Submit();

        Assert.Equal(("Theirs", "Mine"), (stored, store.Name));
        toasts.Shown(Changed).Once();
    }

    [Fact]
    public async Task A_value_with_no_equality_of_its_own_counts_as_changed()
    {
        var store = new Store("Trailer 7") { Photo = [1, 2, 3] };
        using var toasts = Toast.Fake();
        var page = Rendered.Render(new Host(store));
        store.Version++;

        await page.On("form").Submit();

        Assert.Equal(0, store.Saves);
        toasts.Shown(Changed).Once();
    }

    // The fake keeps what it was handed; the action on a toast is read off it.
    private static ToastMessage LastToast(ToastFake toasts) =>
        ((List<ToastMessage>)typeof(ToastFake).GetField("_shown", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(toasts)!)[^1];

    /// <summary>One stored trailer: a save at another version than its own is refused, as a generated entry refuses it.</summary>
    private sealed class Store(string name)
    {
        internal const string StaleSentence = "Someone else changed this in the meantime. Reload it and try again.";

        internal string Name { get; private set; } = name;

        internal int Version { get; set; } = 1;

        internal byte[]? Photo { get; init; }

        internal bool Deleted { get; set; }

        internal bool WrittenBeforeEachSubmit { get; set; }

        internal bool RefusesAnother { get; init; }

        internal int Submits { get; private set; }

        internal int Saves { get; private set; }

        internal void SaveElsewhere(string name) => (Name, Version) = (name, Version + 1);

        internal Task<TrailerInput?> Load() =>
            Task.FromResult(Deleted ? null : new TrailerInput(new RowVersion(Version)) { Name = Name, Photo = Photo?.ToArray() });

        internal Task Submit(TrailerInput input)
        {
            Submits++;
            Version += WrittenBeforeEachSubmit ? 1 : 0;
            if (RefusesAnother || input.Version.Value != Version)
            {
                throw new Stale(StaleSentence);
            }

            (Name, Version, Saves) = (input.Name, Version + 1, Saves + 1);
            return Task.CompletedTask;
        }
    }

    // As the generator writes a form's model: its values told one by one, the pin among those it cannot read.
    [FormOver(typeof(Store))]
    public sealed class TrailerInput(RowVersion version) : IStoredFields
    {
        private RowVersion _version = version;

        public RowVersion Version => _version;

        public string Name { get; set; } = "";

        public string? Pin { get; set; }

        public byte[]? Photo { get; set; }

        RowVersion IStoredFields.Version { get => _version; set => _version = value; }

        void IStoredFields.Tell(ICollection<object?> shown, ICollection<object?> unread)
        {
            shown.Add(Name);
            shown.Add(Photo);
            unread.Add(Pin);
        }
    }

    private sealed class Host(Store store) : Component
    {
        internal Action<TrailerInput>? Start { get; init; }

        internal bool Summary { get; init; }

        protected override Component? Render()
        {
            var form = OperationForms.Of<TrailerInput>(7, _ => store.Load(), (input, _) => store.Submit(input), static () => true).Saved(Saved);
            return (Start is { } start ? form.Starting(start) : form)[f => [
                Input.Bind(() => f.Name).Id("name"),
                Input.Bind(() => f.Pin).Id("pin"),
                Summary ? Validation.Summary.Template(entries => Ul[entries.Select(e => (Component)Li.Key(e.Message)[e.Message])]) : null,
                Button["Save"],
            ]];
        }
    }
}
