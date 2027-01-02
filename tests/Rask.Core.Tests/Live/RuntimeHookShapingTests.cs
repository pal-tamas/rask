using System.Text.Json;

namespace Rask.Core.Tests.Live;

/// <summary>
///     The pure half of the runtime's behaviour hooks: what a mask makes of what was typed, which characters a
///     one-time-code cell takes, the triangle towards a submenu, and the attributes a hook holds against a render.
/// </summary>
/// <remarks>
///     Drives the production <c>rask-field.ts</c>, <c>rask-hooks/mask.ts</c>, <c>rask-hooks/otp.ts</c>, <c>rask-menu.ts</c> and <c>rask-owned.ts</c>
///     in-process on Jint (<c>RuntimeHooksFixture.ts</c>). The expected strings are what Flux UI's live input
///     page produced for the same keys on 2026-10-07; the pointer, focus and top-layer half of every hook is
///     driven in a real browser by the <c>RuntimeHook*Tests</c> of <c>Rask.Server.E2E.Tests</c>.
/// </remarks>
public sealed class RuntimeHookShapingTests
{
    private static JsonElement Run() => ScriptFixture.Run("RuntimeHooksFixture");

    [Fact]
    public void A_pattern_drops_what_does_not_fit_and_writes_a_literal_only_before_a_character()
    {
        var root = Run();

        var pattern = root.GetProperty("pattern");

        Assert.Equal("(716) 123-4567", pattern.GetProperty("noisy").GetProperty("value").GetString());
        Assert.Equal("(7", pattern.GetProperty("one").GetString());
        Assert.Equal("(716", pattern.GetProperty("three").GetString());
        Assert.Equal("(716) 1", pattern.GetProperty("four").GetString());
        Assert.Equal("ab-12", pattern.GetProperty("letters").GetString());
        Assert.Equal("a1b2", pattern.GetProperty("either").GetString());
        Assert.Equal(string.Empty, pattern.GetProperty("empty").GetString());
    }

    [Fact]
    public void A_character_typed_in_the_middle_of_a_pattern_keeps_the_caret_behind_it()
    {
        var root = Run();

        var inserted = root.GetProperty("pattern").GetProperty("inserted");

        Assert.Equal("(715) 612-3456", inserted.GetProperty("value").GetString());
        Assert.Equal(4, inserted.GetProperty("caret").GetInt32());
    }

    [Fact]
    public void An_amount_is_grouped_as_it_is_typed_and_keeps_two_decimals()
    {
        var root = Run();

        var money = root.GetProperty("money");
        var steps = money.GetProperty("steps").EnumerateArray().Select(e => e.GetString()).ToArray();

        Assert.Equal(["1", "123", "1,234", "1,234,567", "1,234,567.", "1,234,567.8", "1,234,567.89"], steps);
        Assert.Equal("-12.56", money.GetProperty("noisy").GetString());
        Assert.Equal("19,234,567.89", money.GetProperty("inserted").GetProperty("value").GetString());
        Assert.Equal(2, money.GetProperty("inserted").GetProperty("caret").GetInt32());
    }

    [Fact]
    public void An_amount_takes_its_marks_and_its_decimals_from_the_attribute()
    {
        var root = Run();

        var money = root.GetProperty("money");

        Assert.Equal("1.234.567,89", money.GetProperty("european").GetString());
        // The one dot of a text is the decimal mark where a dot groups nothing; beside a comma, or twice, it grouped. The last two: where it groups, and with no decimals.
        Assert.Equal(
            ["12,5", "1 234,5", "0,05", ",5", "1,23", "1 234,56", "1 234 567", "-2,5", "12,", "125", "12"],
            money.GetProperty("dots").EnumerateArray().Select(static t => t.GetString()));
        Assert.Equal("1,234", money.GetProperty("whole").GetString()); // 1234.5 where there are no decimals
        Assert.Equal("007", money.GetProperty("zeros").GetString());
        // Left: as many decimals as the rule says, or no zero at the end; an empty field and a minus stay what they are.
        Assert.Equal(
            ["10 000,50", "10 000,00", "10 000,00", "-3,456", "7", "", "-", "10 000,5", "10 000", "0,05", "1.50"],
            money.GetProperty("settled").EnumerateArray().Select(static t => t.GetString()));
        Assert.Equal(
            ["True", "False", "True", "False"],
            money.GetProperty("reads").EnumerateArray().Select(static texts => string.Join(' ', texts.EnumerateArray().Select(static reads => reads.GetBoolean()).Distinct())));
        Assert.Equal(["12,345", "12,5 Ft"], money.GetProperty("unsettled").EnumerateArray().Select(static t => t.GetString()));
    }

    [Fact]
    public void A_one_time_code_keeps_only_the_characters_its_mode_accepts()
    {
        var root = Run();

        var otp = root.GetProperty("otp");

        Assert.Equal("987654", otp.GetProperty("numeric").GetString());
        Assert.Equal("abc", otp.GetProperty("alpha").GetString());
        Assert.Equal("a1b2", otp.GetProperty("alphanumeric").GetString());
    }

    [Fact]
    public void The_safe_area_is_the_triangle_from_the_pointer_to_the_near_edge_of_the_flyout()
    {
        var root = Run();

        var right = root.GetProperty("area").GetProperty("right");
        var left = root.GetProperty("area").GetProperty("left");

        Assert.Equal(100, right.GetProperty("left").GetDouble());
        Assert.Equal(40, right.GetProperty("top").GetDouble());
        Assert.Equal(100, right.GetProperty("width").GetDouble());
        Assert.Equal(100, right.GetProperty("height").GetDouble());
        Assert.Equal("polygon(0px 10px, 100px 0px, 100px 100px)", right.GetProperty("clip").GetString());
        Assert.Equal(200, left.GetProperty("left").GetDouble());
        Assert.Equal("polygon(100px 10px, 0px 0px, 0px 100px)", left.GetProperty("clip").GetString());
    }

    [Fact]
    public void A_key_list_names_keys_as_the_browser_does_with_Space_and_Arrows_as_its_two_words()
    {
        var root = Run();

        var listed = root.GetProperty("keys").GetProperty("listed").EnumerateArray().Select(e => e.GetBoolean()).ToArray();

        Assert.Equal([true, true, true, false, false], listed);
    }

    [Fact]
    public void A_roving_group_wraps_at_both_ends_and_a_list_scrolls_by_the_least_that_shows_the_row()
    {
        var root = Run();

        var keys = root.GetProperty("keys");

        Assert.Equal([0, 2, 2, -1], keys.GetProperty("rove").EnumerateArray().Select(e => e.GetInt32()).ToArray());
        Assert.Equal([-30, 0, 20, 50], keys.GetProperty("scroll").EnumerateArray().Select(e => e.GetInt32()).ToArray());
    }

    [Fact]
    public void A_search_finds_its_words_anywhere_in_a_row_whatever_the_case_or_the_accents_and_in_its_keywords()
    {
        var root = Run();

        var list = root.GetProperty("list");
        var search = list.GetProperty("search").EnumerateArray().Select(Words).ToArray();

        Assert.Equal(["osterreich", "cafe au lait"], Words(list.GetProperty("fold")));
        Assert.Equal(["Accounting", "Consulting"], search[0]);
        Assert.Equal(["Design services", "Web development", "Legal services", "Other"], search[1]);
        Assert.Equal(7, search[2].Length);
        Assert.Empty(search[3]);
        Assert.Equal(["Fruit"], Words(list.GetProperty("keywords")));
        Assert.Equal(["Something else"], Words(list.GetProperty("kept")));
    }

    [Fact]
    public void The_create_row_is_offered_once_what_is_typed_is_long_enough_and_names_no_option()
    {
        var root = Run();

        var offered = root.GetProperty("list").GetProperty("create").EnumerateArray().Select(e => e.GetBoolean()).ToArray();

        // "n", "ne", "security", "Sécurity", nothing typed; a list that always offers it; a list with no create row.
        Assert.Equal([false, true, false, false, false, true, false], offered);
    }

    [Fact]
    public void The_arrows_step_over_a_row_that_is_off_and_stop_at_either_end_and_letters_jump_to_the_row_that_starts_with_them()
    {
        var root = Run();

        var list = root.GetProperty("list");

        Assert.Equal([2, 2, 0, 1, 1], list.GetProperty("step").EnumerateArray().Select(e => e.GetInt32()).ToArray());
        // "l" from no row: Legal services. "le" from there: still it. "d" from Design services: itself again, the
        // only one. "dd": the same letter twice. "zz": nobody's. "a" with Accounting off: nobody's.
        Assert.Equal([4, 4, 1, 1, -1, -1], list.GetProperty("ahead").EnumerateArray().Select(e => e.GetInt32()).ToArray());
    }

    [Fact]
    public void Focus_out_of_a_menu_or_handed_back_after_a_press_is_told_from_focus_the_keyboard_moved()
    {
        var root = Run();

        var handed = root.GetProperty("handed").EnumerateArray().Select(e => e.GetBoolean()).ToArray();

        Assert.Equal([true, true, true, false, false, false], handed);
    }

    private static string[] Words(JsonElement array) => [.. array.EnumerateArray().Select(e => e.GetString()!)];

    [Fact]
    public void A_pointer_becomes_a_fraction_of_the_track_inside_the_inset_and_never_leaves_zero_to_one()
    {
        var root = Run();

        var drag = root.GetProperty("drag");

        Assert.Equal([0, 0.25, 1, 0], drag.GetProperty("fractions").EnumerateArray().Select(e => e.GetDouble()).ToArray());
        Assert.Equal(["0.3333", "1", "0"], drag.GetProperty("text").EnumerateArray().Select(e => e.GetString()).ToArray());
    }

    [Fact]
    public void A_required_global_is_a_plain_identifier_the_scope_has_and_nothing_else()
    {
        var root = Run();

        var provided = root.GetProperty("requires").EnumerateArray().Select(e => e.GetBoolean()).ToArray();

        Assert.Equal([true, false, false, false], provided);
    }

    [Fact]
    public void Upload_progress_is_a_whole_percent_rounded_down_and_never_over_a_hundred()
    {
        var root = Run();

        var progress = root.GetProperty("progress").EnumerateArray().Select(e => e.GetString()).ToArray();

        Assert.Equal(["0%", "12%", "99%", "100%"], progress);
    }

    [Fact]
    public void Slides_rest_where_neither_end_is_left_empty_and_a_fast_pull_goes_one_on()
    {
        var root = Run();

        var slides = root.GetProperty("slides");
        int[] Places(string name) => [.. slides.GetProperty(name).EnumerateArray().Select(static at => at.GetInt32())];

        Assert.Equal([0, 100, 200, 300, 400], Places("one"));
        Assert.Equal([0, 100, 200], Places("three"));
        Assert.Equal([0], Places("few"));
        Assert.Equal([0], Places("none"));
        Assert.Equal([1, 1, 1, 2], new[] { "slow", "fast", "back", "past" }.Select(name => slides.GetProperty(name).GetInt32()));
    }

    [Fact]
    public void The_row_nearest_the_pointer_changes_at_the_midpoint_and_a_tooltip_flips_when_it_would_leave_the_frame()
    {
        var root = Run();

        var plot = root.GetProperty("plot");

        Assert.Equal([0, 0, 1, -1], plot.GetProperty("nearest").EnumerateArray().Select(e => e.GetInt32()).ToArray());
        Assert.Equal([60, 400 - 80, 311 - 10 - 80], plot.GetProperty("beside").EnumerateArray().Select(e => e.GetInt32()).ToArray());
        Assert.Equal("300 100", plot.GetProperty("size").GetString());
    }

    [Fact]
    public void A_plots_text_reads_its_rows_line_and_a_box_half_a_pixel_off_is_the_box_the_field_says()
    {
        var root = Run();

        var plot = root.GetProperty("plot");

        Assert.Equal(["a", "", "c", "", ""], plot.GetProperty("lines").EnumerateArray().Select(e => e.GetString()).ToArray());
        Assert.Equal([true, true, false, true, false], plot.GetProperty("same").EnumerateArray().Select(e => e.GetBoolean()).ToArray());
    }

    [Fact]
    public void A_digit_no_second_could_follow_finishes_its_part_and_one_too_many_starts_the_part_again()
    {
        var root = Run();

        var segments = root.GetProperty("segments");
        string?[] Texts(string name) => segments.GetProperty(name).EnumerateArray().Select(e => e.GetString()).ToArray();

        Assert.Equal(["03.", "01", "12.", "03."], Texts("month"));
        Assert.Equal(["01.", "00"], Texts("zeros"));
        Assert.Equal(["02", "03.", "23.", "06."], Texts("hour"));
        Assert.Equal(["0026", "0206", "2026."], Texts("year"));
    }

    [Fact]
    public void A_short_year_lands_within_twenty_years_ahead_and_a_pasted_date_is_read_in_the_order_of_the_parts()
    {
        var root = Run();

        var segments = root.GetProperty("segments");
        string?[] Texts(string name) => segments.GetProperty(name).EnumerateArray().Select(e => e.GetString()).ToArray();

        Assert.Equal(["2026", "2046", "1947", "2005", "0202"], Texts("pivot"));
        Assert.Equal([29, 28, 29, 28, 30, 31], segments.GetProperty("days").EnumerateArray().Select(e => e.GetInt32()).ToArray());
        Assert.Equal(["2026-03-14", "2026-03-14", "2026-03-14", null, null], Texts("pasted"));
    }

    [Fact]
    public void A_hook_holds_one_attribute_of_one_element_until_it_lets_go()
    {
        var root = Run();

        var owned = root.GetProperty("owned");

        Assert.True(owned.GetProperty("held").GetBoolean());
        Assert.False(owned.GetProperty("otherName").GetBoolean());
        Assert.False(owned.GetProperty("otherElement").GetBoolean());
        Assert.True(owned.GetProperty("released").GetBoolean());
        Assert.True(owned.GetProperty("checked").GetBoolean());
    }

    // A landing as the fixture writes it: x, y and the height it is held to, "-" when it is not.
    private static string Landed(JsonElement landing) =>
        string.Join(' ', landing.EnumerateArray().Select(part => part.ValueKind == JsonValueKind.Null ? "-" : part.GetDouble().ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void A_panel_with_room_lands_where_it_asked_and_one_without_takes_the_other_side_or_the_other_alignment()
    {
        var root = Run();

        var place = root.GetProperty("place");
        var over = place.GetProperty("over").EnumerateArray().Select(Landed).ToArray();

        Assert.Equal("800 445 -", Landed(place.GetProperty("fits")));
        // Its bottom edge 5 px over the viewport's still fits — and a pixel lower it goes over the trigger.
        Assert.Equal(["800 545 -", "800 785 290", "800 446 -"], over);
        Assert.Equal("1708 445 -", Landed(place.GetProperty("end")));
        Assert.Equal("1661 445 -", Landed(place.GetProperty("near")));
        Assert.Equal("1694 645 -", Landed(place.GetProperty("corner")));
        Assert.Equal("40 445 -", Landed(place.GetProperty("start")));
    }

    [Fact]
    public void A_panel_no_alignment_keeps_in_view_is_slid_back_5_px_inside_and_one_wider_than_the_viewport_keeps_its_start_in_view()
    {
        var root = Run();

        var place = root.GetProperty("place");
        var phone = place.GetProperty("phone").EnumerateArray().Select(Landed).ToArray();

        Assert.Equal("5 445 -", Landed(place.GetProperty("centred")));
        Assert.Equal("5 445 -", Landed(place.GetProperty("wide")));
        Assert.Equal(["193 345 -", "5 345 -"], phone);
    }

    [Fact]
    public void An_offset_turns_with_the_alignment_and_a_panel_beside_its_trigger_turns_to_the_other_side()
    {
        var root = Run();

        var place = root.GetProperty("place");
        var offset = place.GetProperty("offset").EnumerateArray().Select(Landed).ToArray();
        var beside = place.GetProperty("beside").EnumerateArray().Select(Landed).ToArray();

        Assert.Equal(["832 445 -", "1691 445 -"], offset);
        Assert.Equal(["931 275 -", "1592 275 -", "931 785 -"], beside);
        Assert.Equal("734 445 -", Landed(place.GetProperty("rtl")));
    }

    [Fact]
    public void A_panel_taller_than_the_room_takes_the_roomier_side_and_is_held_to_what_is_left_five_pixels_from_the_edge()
    {
        var root = Run();

        var place = root.GetProperty("place");
        var tall = place.GetProperty("tall").EnumerateArray().Select(Landed).ToArray();
        var brim = place.GetProperty("brim").EnumerateArray().Select(Landed).ToArray();

        Assert.Equal(["800 445 630", "800 5 530", "931 5 1070"], tall);
        // What the hook then does with a height the panel barely scrolls in is a browser's to show
        // (RuntimeHookPlaceTests): this is the height it is offered.
        Assert.Equal(["800 345 -", "800 5 290", "800 6 -"], brim);
    }

    [Fact]
    public void A_row_menu_taller_than_a_phone_is_held_inside_the_viewport_from_a_row_at_the_top_the_middle_and_the_bottom()
    {
        var root = Run();

        var rowMenu = root.GetProperty("place").GetProperty("rowMenu").EnumerateArray().Select(Landed).ToArray();

        // Under the row at the top, held to the 488 px left above the edge; over the rows lower down, from 5 px under
        // the top. Slid back from the right edge each time: its end on the ⋯'s, 25 px past it, would hang 19 px off.
        Assert.Equal(["193 107 488", "193 5 290", "193 5 550"], rowMenu);
    }

    [Fact]
    public void A_held_height_leaves_room_for_the_padding_and_border_a_box_without_a_reset_adds_to_it()
    {
        var root = Run();

        var frame = root.GetProperty("place").GetProperty("frame").EnumerateArray().Select(side => side.GetDouble()).ToArray();

        Assert.Equal([12d, 0d], frame);
    }

    [Fact]
    public void A_menu_at_the_pointer_reaches_back_from_it_and_opens_over_it_at_the_bottom_of_the_viewport()
    {
        var root = Run();

        var pointer = root.GetProperty("place").GetProperty("pointer").EnumerateArray().Select(Landed).ToArray();

        // At the left edge its end on the pointer would put it out of view: its start goes there instead. One
        // taller than the viewport is held to the room under the pointer; one not to be held runs past the edge.
        Assert.Equal(["400 305 -", "100 955 -", "400 305 770", "400 305 -"], pointer);
    }

    [Fact]
    public void A_button_says_it_copied_for_as_long_as_Flux_shows_its_tick()
    {
        var root = Run();

        var shown = root.GetProperty("copiedMs").GetInt32();

        Assert.Equal(2000, shown);
    }
}
