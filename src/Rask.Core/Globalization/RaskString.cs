namespace Rask.Core.Globalization;

/// <summary>
///     Every user-visible string the framework itself renders.
/// </summary>
/// <remarks>
///     <para>
///         A closed enum rather than string keys, because the framework's own text is a <em>closed</em>
///         set: the lookup is an <c>int</c> switch with no hashing, an unknown key cannot be written,
///         and — the part that matters most in practice — this file is the single enumerable answer to
///         "what English does Rask put on a page?", which nobody could produce before.
///     </para>
///     <para>
///         The enum lives in Core and names the UI kit's concepts (<see cref="PickerClear" />,
///         <see cref="PaginationSummary" />). That is a small deliberate leak: Rask ships as one product,
///         the kit already depends on Core, and the alternative — a key registry per library — trades a closed compile-checked set for
///         stringly-typed keys in three places instead of one.
///     </para>
///     <para>
///         A text that carries values numbers them — <c>{0}</c>, <c>{1}</c> — and is read with
///         <c>RaskStrings.Get(key, english, value…)</c>, so a translation can put them in its own order.
///     </para>
/// </remarks>
public enum RaskString
{
    /// <summary>The previous-month control's accessible name in a date picker. English: <c>Previous month</c></summary>
    PickerPreviousMonth,

    /// <summary>The next-month control's accessible name in a date picker. English: <c>Next month</c></summary>
    PickerNextMonth,

    /// <summary>The hour column's label in a time picker. English: <c>Hour</c></summary>
    PickerHour,

    /// <summary>The minute column's label in a time picker. English: <c>Minute</c></summary>
    PickerMinute,

    /// <summary>The seconds column's label in a time picker. English: <c>Second</c></summary>
    PickerSecond,

    /// <summary>The clear (×) control's accessible name in a picker. English: <c>Clear</c></summary>
    PickerClear,

    /// <summary>The heading of the built-in not-found page, and the title of its tab. English: <c>Page not found</c></summary>
    NotFoundTitle,

    /// <summary>
    ///     The sentence of the built-in not-found page, with the path that was asked for written into its <c>{0}</c>.
    ///     English: <c>No route is registered for {0}.</c>
    /// </summary>
    NotFoundBody,

    /// <summary>The link back to the home page on the built-in not-found page. English: <c>Back to home</c></summary>
    NotFoundBackHome,

    /// <summary>The heading of the built-in error page. English: <c>Something went wrong</c></summary>
    ErrorHeading,

    /// <summary>The retry control on the built-in error page. English: <c>Try again</c></summary>
    ErrorTryAgain,

    /// <summary>The reload control on the built-in error page. English: <c>Reload this page</c></summary>
    ErrorReload,

    /// <summary>
    ///     The counted pager's summary: the first result shown, the last, and how many there are.
    ///     English: <c>Showing {0} to {1} of {2} results</c>
    /// </summary>
    PaginationSummary,

    /// <summary>The previous-page control's accessible name in a counted pager. English: <c>« Previous</c></summary>
    PaginationPrevious,

    /// <summary>The next-page control's accessible name in a counted pager. English: <c>Next »</c></summary>
    PaginationNext,

    /// <summary>The accessible name of the calendar's shortcut back to today. English: <c>Today</c></summary>
    CalendarToday,

    /// <summary>What a date picker says while no date is chosen. English: <c>Select a date</c></summary>
    DatePickerPlaceholder,

    /// <summary>What a range date picker says while no range is chosen. English: <c>Select a date range</c></summary>
    DatePickerRangePlaceholder,

    /// <summary>The button that confirms a date picker's waiting choice. English: <c>Select date</c></summary>
    DatePickerConfirm,

    /// <summary>The button that drops a date picker's waiting choice. English: <c>Cancel</c></summary>
    DatePickerCancel,

    /// <summary>The month part's accessible name in a typed date. English: <c>Month</c></summary>
    DatePickerMonth,

    /// <summary>The day part's accessible name in a typed date. English: <c>Day</c></summary>
    DatePickerDay,

    /// <summary>The year part's accessible name in a typed date. English: <c>Year</c></summary>
    DatePickerYear,

    /// <summary>What the month part of a typed date shows while empty. English: <c>mm</c></summary>
    DatePickerMonthPlaceholder,

    /// <summary>What the day part of a typed date shows while empty. English: <c>dd</c></summary>
    DatePickerDayPlaceholder,

    /// <summary>What the year part of a typed date shows while empty. English: <c>yyyy</c></summary>
    DatePickerYearPlaceholder,

    /// <summary>The date range preset for today. English: <c>Today</c></summary>
    DateRangePresetToday,

    /// <summary>The date range preset for yesterday. English: <c>Yesterday</c></summary>
    DateRangePresetYesterday,

    /// <summary>The date range preset for this week. English: <c>This Week</c></summary>
    DateRangePresetThisWeek,

    /// <summary>The date range preset for last week. English: <c>Last Week</c></summary>
    DateRangePresetLastWeek,

    /// <summary>The date range preset for the last seven days. English: <c>Last 7 Days</c></summary>
    DateRangePresetLast7Days,

    /// <summary>The date range preset for this month. English: <c>This Month</c></summary>
    DateRangePresetThisMonth,

    /// <summary>The date range preset for last month. English: <c>Last Month</c></summary>
    DateRangePresetLastMonth,

    /// <summary>The date range preset for this quarter. English: <c>This Quarter</c></summary>
    DateRangePresetThisQuarter,

    /// <summary>The date range preset for last quarter. English: <c>Last Quarter</c></summary>
    DateRangePresetLastQuarter,

    /// <summary>The date range preset for this year. English: <c>This Year</c></summary>
    DateRangePresetThisYear,

    /// <summary>The date range preset for last year. English: <c>Last Year</c></summary>
    DateRangePresetLastYear,

    /// <summary>The date range preset for the last fourteen days. English: <c>Last 14 Days</c></summary>
    DateRangePresetLast14Days,

    /// <summary>The date range preset for the last thirty days. English: <c>Last 30 Days</c></summary>
    DateRangePresetLast30Days,

    /// <summary>The date range preset for the last three months. English: <c>Last 3 Months</c></summary>
    DateRangePresetLast3Months,

    /// <summary>The date range preset for the last six months. English: <c>Last 6 Months</c></summary>
    DateRangePresetLast6Months,

    /// <summary>The date range preset from the first of the year to today. English: <c>Year to Date</c></summary>
    DateRangePresetYearToDate,

    /// <summary>The date range preset for tomorrow. English: <c>Tomorrow</c></summary>
    DateRangePresetTomorrow,

    /// <summary>The date range preset for next week. English: <c>Next Week</c></summary>
    DateRangePresetNextWeek,

    /// <summary>The date range preset for the next seven days. English: <c>Next 7 Days</c></summary>
    DateRangePresetNext7Days,

    /// <summary>The date range preset for next month. English: <c>Next Month</c></summary>
    DateRangePresetNextMonth,

    /// <summary>The date range preset for next quarter. English: <c>Next Quarter</c></summary>
    DateRangePresetNextQuarter,

    /// <summary>The date range preset for next year. English: <c>Next Year</c></summary>
    DateRangePresetNextYear,

    /// <summary>The date range preset for the next fourteen days. English: <c>Next 14 Days</c></summary>
    DateRangePresetNext14Days,

    /// <summary>The date range preset for the next thirty days. English: <c>Next 30 Days</c></summary>
    DateRangePresetNext30Days,

    /// <summary>The date range preset for the next three months. English: <c>Next 3 Months</c></summary>
    DateRangePresetNext3Months,

    /// <summary>The date range preset for the next six months. English: <c>Next 6 Months</c></summary>
    DateRangePresetNext6Months,

    /// <summary>The date range preset with no start. English: <c>All Time</c></summary>
    DateRangePresetAllTime,

    /// <summary>The date range preset for a range picked by hand. English: <c>Custom</c></summary>
    DateRangePresetCustom,

    /// <summary>What a select's list says while its options load. English: <c>Loading...</c></summary>
    SelectLoading,

    /// <summary>What a select's list says when nothing matches. English: <c>No results found</c></summary>
    SelectEmpty,

    /// <summary>What a select's search box shows while empty. English: <c>Search...</c></summary>
    SelectSearchPlaceholder,

    /// <summary>The accessible name of the control that empties a select's search box. English: <c>Clear command input</c></summary>
    SelectSearchClear,

    /// <summary>The accessible name of the control that clears a select's choice. English: <c>Clear selected</c></summary>
    SelectClear,

    /// <summary>The word after the count when a select holds several choices: "3 selected". English: <c>selected</c></summary>
    SelectSelectedSuffix,

    /// <summary>What a time picker says while no time is chosen. English: <c>Select a time</c></summary>
    TimePickerPlaceholder,

    /// <summary>The accessible name of the morning-or-afternoon part of a typed time. English: <c>AM/PM</c></summary>
    TimePickerMeridiem,

    /// <summary>What the hour part of a typed time shows while empty. English: <c>hh</c></summary>
    TimePickerHourPlaceholder,

    /// <summary>What the minute part of a typed time shows while empty. English: <c>mm</c></summary>
    TimePickerMinutePlaceholder,

    /// <summary>The accessible name of the rich text editor's box. English: <c>Rich text editor</c></summary>
    EditorLabel,

    /// <summary>The accessible name of the editor's toolbar. English: <c>Formatting</c></summary>
    EditorToolbar,

    /// <summary>The tooltip of the editor's bold button. English: <c>Bold</c></summary>
    EditorBold,

    /// <summary>The tooltip of the editor's italic button. English: <c>Italic</c></summary>
    EditorItalic,

    /// <summary>The tooltip of the editor's strikethrough button. English: <c>Strikethrough</c></summary>
    EditorStrike,

    /// <summary>The tooltip of the editor's underline button. English: <c>Underline</c></summary>
    EditorUnderline,

    /// <summary>The tooltip of the editor's bullet list button. English: <c>Bullet list</c></summary>
    EditorBullet,

    /// <summary>The tooltip of the editor's ordered list button. English: <c>Ordered list</c></summary>
    EditorOrdered,

    /// <summary>The tooltip of the editor's blockquote button. English: <c>Blockquote</c></summary>
    EditorBlockquote,

    /// <summary>The tooltip of the editor's code button. English: <c>Code</c></summary>
    EditorCode,

    /// <summary>The tooltip of the editor's highlight button. English: <c>Highlight</c></summary>
    EditorHighlight,

    /// <summary>The tooltip of the editor's subscript button. English: <c>Subscript</c></summary>
    EditorSubscript,

    /// <summary>The tooltip of the editor's superscript button. English: <c>Superscript</c></summary>
    EditorSuperscript,

    /// <summary>The tooltip of the editor's undo button. English: <c>Undo</c></summary>
    EditorUndo,

    /// <summary>The tooltip of the editor's redo button. English: <c>Redo</c></summary>
    EditorRedo,

    /// <summary>
    ///     The tooltip of the editor's link button, and the name of the control that inserts the link.
    ///     English: <c>Insert link</c>
    /// </summary>
    EditorLink,

    /// <summary>The accessible name of the control that removes a link in the editor. English: <c>Unlink</c></summary>
    EditorUnlink,

    /// <summary>The tooltip of the editor's alignment select. English: <c>Align</c></summary>
    EditorAlign,

    /// <summary>The editor's left alignment option. English: <c>Left</c></summary>
    EditorAlignLeft,

    /// <summary>The editor's center alignment option. English: <c>Center</c></summary>
    EditorAlignCenter,

    /// <summary>The editor's right alignment option. English: <c>Right</c></summary>
    EditorAlignRight,

    /// <summary>The tooltip and the list name of the editor's heading select. English: <c>Styles</c></summary>
    EditorHeading,

    /// <summary>The editor's plain text option in the heading select. English: <c>Text</c></summary>
    EditorHeadingText,

    /// <summary>The editor's first-level heading option. English: <c>Heading 1</c></summary>
    EditorHeading1,

    /// <summary>The editor's second-level heading option. English: <c>Heading 2</c></summary>
    EditorHeading2,

    /// <summary>The editor's third-level heading option. English: <c>Heading 3</c></summary>
    EditorHeading3,

    /// <summary>The accessible name of an input's clear control. English: <c>Clear input</c></summary>
    InputClear,

    /// <summary>The accessible name of an input's copy control. English: <c>Copy to clipboard</c></summary>
    InputCopy,

    /// <summary>The accessible name of a password input's reveal control. English: <c>Toggle password visibility</c></summary>
    InputTogglePassword,

    /// <summary>The button of a file input that takes one file. English: <c>Choose file</c></summary>
    InputChooseFile,

    /// <summary>The button of a file input that takes several files. English: <c>Choose files</c></summary>
    InputChooseFiles,

    /// <summary>What a file input says while it holds no file. English: <c>No file chosen</c></summary>
    InputNoFile,

    /// <summary>The accessible name of a modal's close control. English: <c>Close modal</c></summary>
    ModalClose,

    /// <summary>The button of the leave dialog that keeps the reader on the page. English: <c>Stay</c></summary>
    ConfirmLeaveStay,

    /// <summary>The button of the leave dialog that leaves the page. English: <c>Leave</c></summary>
    ConfirmLeaveLeave,

    /// <summary>
    ///     The accessible name of one cell of a one-time code: its place, and how many cells there are.
    ///     English: <c>Character {0} of {1}</c>
    /// </summary>
    OtpCharacter,

    /// <summary>What a range slider's first thumb says its value is. English: <c>{0} start range</c></summary>
    SliderRangeStart,

    /// <summary>What a range slider's second thumb says its value is. English: <c>{0} end range</c></summary>
    SliderRangeEnd,

    /// <summary>The accessible name of the control that opens, closes or collapses the sidebar. English: <c>Toggle sidebar</c></summary>
    SidebarToggle,

    /// <summary>The accessible name of the sidebar's search box when it has no placeholder. English: <c>Search</c></summary>
    SidebarSearch,

    /// <summary>What a command palette says when nothing matches. English: <c>No results found</c></summary>
    CommandEmpty,

    /// <summary>The accessible name of the control that removes a file from an upload's list. English: <c>Remove file</c></summary>
    FileItemRemove,

    /// <summary>
    ///     What a field that must be filled says when it is left empty and its type has no words of its own.
    ///     English: <c>This field is required.</c>
    /// </summary>
    ValidationRequired,

    /// <summary>
    ///     What a whole-number field says of text that is no whole number: a fraction, a lone minus.
    ///     English: <c>Enter a whole number.</c>
    /// </summary>
    ValidationWholeNumber,

    /// <summary>What a number field says of text that is no number. English: <c>Enter a number.</c></summary>
    ValidationNumber,

    /// <summary>
    ///     What a number field says of a number its type cannot hold, too large or too small.
    ///     English: <c>The number is out of range.</c>
    /// </summary>
    ValidationNumberRange,

    /// <summary>What a date field says of a date half typed or one that does not exist. English: <c>Enter a valid date.</c></summary>
    ValidationDate,

    /// <summary>What a time field says of a time half typed or one that does not exist. English: <c>Enter a valid time.</c></summary>
    ValidationTime,

    /// <summary>
    ///     What the person is told when a form's save threw: in a toast, or in the form's own messages.
    ///     English: <c>The save failed. Please try again.</c>
    /// </summary>
    FormSaveFailed,

    /// <summary>
    ///     What the error page says in place of the exception, with the reference the log line carries written into its
    ///     <c>{0}</c>.
    ///     English: <c>The problem has been recorded. If it keeps happening, quote this reference: {0}</c>
    /// </summary>
    ErrorReference,

    /// <summary>
    ///     What the person is told, in a toast, when a handler of theirs — a click, a change — threw and no boundary of the app's
    ///     own was there to take it.
    ///     English: <c>That did not work. Please try again.</c>
    /// </summary>
    HandlerFailed,

    /// <summary>The title of the tab while the error page stands in for the whole app. English: <c>Application error</c></summary>
    ErrorTitle,
    /// <summary>
    ///     The accessible name of the button that opens a color picker while no color is chosen.
    ///     English: <c>Open color picker</c>
    /// </summary>
    ColorPickerOpen,

    /// <summary>
    ///     The accessible name of the button that opens a color picker, with the chosen color written into its <c>{0}</c>.
    ///     English: <c>Open color picker, {0}</c>
    /// </summary>
    ColorPickerOpenWith,

    /// <summary>The accessible name of the field a color is typed into. English: <c>Color</c></summary>
    ColorPickerInput,

    /// <summary>What a color picker's field shows while empty, in every format but hex. English: <c>Enter a color</c></summary>
    ColorPickerPlaceholder,

    /// <summary>The accessible name of the area a color is dragged out of. English: <c>Saturation and brightness</c></summary>
    ColorPickerArea,

    /// <summary>What kind of control the area of a color picker says it is. English: <c>2D color picker</c></summary>
    ColorPickerAreaRole,

    /// <summary>
    ///     Where the area's thumb stands, the saturation in its <c>{0}</c> and the brightness in its <c>{1}</c>.
    ///     English: <c>Saturation {0}%, brightness {1}%</c>
    /// </summary>
    ColorPickerAreaValue,

    /// <summary>The accessible name of a color picker's hue slider. English: <c>Hue</c></summary>
    ColorPickerHue,

    /// <summary>The accessible name of a color picker's alpha slider. English: <c>Opacity</c></summary>
    ColorPickerOpacity,

    /// <summary>The accessible name of the field inside a color picker's popover. English: <c>Color value</c></summary>
    ColorPickerValue,

    /// <summary>The accessible name of a color picker's palette. English: <c>Color swatches</c></summary>
    ColorPickerSwatches,

    /// <summary>What is announced when a swatch is picked, its name in the <c>{0}</c>. English: <c>{0} selected</c></summary>
    ColorPickerSelected,

    /// <summary>
    ///     The accessible name of the button that picks a color from anywhere on the screen.
    ///     English: <c>Pick a color from the screen</c>
    /// </summary>
    ColorPickerDropper,

    /// <summary>The accessible name of the button that empties a color picker. English: <c>Clear color</c></summary>
    ColorPickerClear,

    /// <summary>The button that closes a color picker's sheet and keeps the color it opened with. English: <c>Cancel</c></summary>
    ColorPickerCancel,

    /// <summary>The button that takes the color a color picker's sheet shows. English: <c>Select</c></summary>
    ColorPickerSelect,

    /// <summary>What a color field says of text that is no color. English: <c>Enter a valid color.</c></summary>
    ValidationColor,

    /// <summary>The name of the red swatch of a color picker's default palette. English: <c>Red</c></summary>
    ColorSwatchRed,

    /// <summary>The name of the orange swatch of a color picker's default palette. English: <c>Orange</c></summary>
    ColorSwatchOrange,

    /// <summary>The name of the amber swatch of a color picker's default palette. English: <c>Amber</c></summary>
    ColorSwatchAmber,

    /// <summary>The name of the yellow swatch of a color picker's default palette. English: <c>Yellow</c></summary>
    ColorSwatchYellow,

    /// <summary>The name of the green swatch of a color picker's default palette. English: <c>Green</c></summary>
    ColorSwatchGreen,

    /// <summary>The name of the teal swatch of a color picker's default palette. English: <c>Teal</c></summary>
    ColorSwatchTeal,

    /// <summary>The name of the sky swatch of a color picker's default palette. English: <c>Sky</c></summary>
    ColorSwatchSky,

    /// <summary>The name of the indigo swatch of a color picker's default palette. English: <c>Indigo</c></summary>
    ColorSwatchIndigo,

    /// <summary>The name of the purple swatch of a color picker's default palette. English: <c>Purple</c></summary>
    ColorSwatchPurple,

    /// <summary>The name of the pink swatch of a color picker's default palette. English: <c>Pink</c></summary>
    ColorSwatchPink,

    /// <summary>The name of the rose swatch of a color picker's default palette. English: <c>Rose</c></summary>
    ColorSwatchRose,

    /// <summary>The name of the orange light swatch of a color picker's default palette. English: <c>Orange light</c></summary>
    ColorSwatchOrangeLight,

    /// <summary>The name of the amber light swatch of a color picker's default palette. English: <c>Amber light</c></summary>
    ColorSwatchAmberLight,

    /// <summary>The name of the lime swatch of a color picker's default palette. English: <c>Lime</c></summary>
    ColorSwatchLime,

    /// <summary>The name of the emerald swatch of a color picker's default palette. English: <c>Emerald</c></summary>
    ColorSwatchEmerald,

    /// <summary>The name of the cyan swatch of a color picker's default palette. English: <c>Cyan</c></summary>
    ColorSwatchCyan,

    /// <summary>The name of the indigo light swatch of a color picker's default palette. English: <c>Indigo light</c></summary>
    ColorSwatchIndigoLight,

    /// <summary>The name of the violet light swatch of a color picker's default palette. English: <c>Violet light</c></summary>
    ColorSwatchVioletLight,

    /// <summary>The name of the pink light swatch of a color picker's default palette. English: <c>Pink light</c></summary>
    ColorSwatchPinkLight,

    /// <summary>The name of the rose light swatch of a color picker's default palette. English: <c>Rose light</c></summary>
    ColorSwatchRoseLight,

    /// <summary>The name of the stone swatch of a color picker's default palette. English: <c>Stone</c></summary>
    ColorSwatchStone,

    /// <summary>The name of the slate swatch of a color picker's default palette. English: <c>Slate</c></summary>
    ColorSwatchSlate,

    /// <summary>The name of the black swatch of a color picker's default palette. English: <c>Black</c></summary>
    ColorSwatchBlack,

    /// <summary>The name of the white swatch of a color picker's default palette. English: <c>White</c></summary>
    ColorSwatchWhite,

    /// <summary>
    ///     The button that writes the range a range date picker holds: on a phone, and where it confirms.
    ///     English: <c>Select range</c>
    /// </summary>
    DatePickerConfirmRange,

    /// <summary>
    ///     The option a phone's list of preset ranges shows while it names none.
    ///     English: <c>Choose predefined range...</c>
    /// </summary>
    DatePickerPresetsPlaceholder,

    /// <summary>What a screen reader calls a carousel: its <c>aria-roledescription</c>. English: <c>carousel</c></summary>
    CarouselRole,

    /// <summary>The accessible name of a carousel. English: <c>Items</c></summary>
    CarouselLabel,

    /// <summary>What a screen reader calls one slide of a carousel: its <c>aria-roledescription</c>. English: <c>slide</c></summary>
    CarouselSlideRole,

    /// <summary>The accessible name of a slide: its place, and how many slides there are. English: <c>{0} of {1}</c></summary>
    CarouselSlideLabel,

    /// <summary>The accessible name of a carousel's previous button. English: <c>Previous slide</c></summary>
    CarouselPrevious,

    /// <summary>The accessible name of a carousel's next button. English: <c>Next slide</c></summary>
    CarouselNext,

    /// <summary>The accessible name of a carousel's row of indicators. English: <c>Choose slide to display</c></summary>
    CarouselIndicators,

    /// <summary>The accessible name of one indicator of a carousel: the slide it shows. English: <c>Show slide {0}</c></summary>
    CarouselShowSlide,

    /// <summary>
    ///     The accessible name of a phone field's country button, before the country it shows.
    ///     English: <c>Change country</c>
    /// </summary>
    PhoneChangeCountry,

    /// <summary>The reconnect overlay's message while the page tries to reach its app again. English: <c>Reconnecting…</c></summary>
    ConnectionReconnecting,

    /// <summary>
    ///     The reconnect overlay's message while the browser reports itself offline.
    ///     English: <c>You're offline — waiting to reconnect…</c>
    /// </summary>
    ConnectionOffline,

    /// <summary>The reconnect overlay's message once the first attempts have failed. English: <c>Still trying to reconnect…</c></summary>
    ConnectionStillTrying,

    /// <summary>The reconnect overlay's button that tries to reconnect at once. English: <c>Retry now</c></summary>
    ConnectionRetry,

    /// <summary>The reconnect overlay's button that reloads the page. English: <c>Reload</c></summary>
    ConnectionReload,

    /// <summary>The reconnect overlay's message while the app is being updated. English: <c>Updating…</c></summary>
    ConnectionUpdating,

    /// <summary>
    ///     The reconnect overlay's message while a sign-in or sign-out reconnects the page.
    ///     English: <c>Authenticating…</c>
    /// </summary>
    ConnectionAuthenticating,

    /// <summary>
    ///     The reconnect overlay's message once the page's session is gone.
    ///     English: <c>Your session timed out. Reload to continue.</c>
    /// </summary>
    ConnectionSessionTimedOut,

    /// <summary>
    ///     The accessible name of a command palette's button that empties its search box.
    ///     English: <c>Clear command input</c>
    /// </summary>
    CommandClear,

    /// <summary>
    ///     The accessible name of a command palette's button that closes the modal it is in.
    ///     English: <c>Close command modal</c>
    /// </summary>
    CommandClose,

    /// <summary>
    ///     What the person is told, in a toast, when they acted on something their account may not do: the handler's
    ///     <c>[Authorize]</c> turned them away and nothing was changed.
    ///     English: <c>You do not have permission to do that.</c>
    /// </summary>
    HandlerForbidden,

    /// <summary>
    ///     What a page says, inside the app's layout, to a signed-in person whose account may not open it.
    ///     English: <c>You do not have permission to view this page.</c>
    /// </summary>
    PageForbidden,

    /// <summary>The title of the dialog an action's <c>Confirm("…")</c> asks in, above the question. English: <c>Confirm</c></summary>
    ConfirmHeading,

    /// <summary>The button of the confirm dialog that lets the action go. English: <c>Yes</c></summary>
    ConfirmYes,

    /// <summary>The button of the confirm dialog that calls the action off. English: <c>No</c></summary>
    ConfirmNo,

    /// <summary>
    ///     A printed PDF's page number, at the foot of every page: <c>{0}</c> is the page, <c>{1}</c> how many there are.
    ///     English: <c>{0} / {1}</c>
    /// </summary>
    PdfPageNumber,

    /// <summary>
    ///     What a table drawn from a query (<c>Ui.Table.Of(query)</c>) says in its one row when the query found nothing.
    ///     English: <c>No results.</c>
    /// </summary>
    TableEmpty,

    /// <summary>The button that opens a filter set's panel, and the panel's heading. English: <c>Filters</c></summary>
    Filters,

    /// <summary>The filter panel's button that takes every filter off. English: <c>Clear filters</c></summary>
    FiltersClear,

    /// <summary>The button beside a filter set's badges that takes every filter off. English: <c>Clear all</c></summary>
    FiltersClearAll,

    /// <summary>The filter panel's button that closes it. English: <c>Close</c></summary>
    FiltersClose,

    /// <summary>
    ///     The accessible name of a filter badge's remove button. <c>{0}</c> is the filter's label.
    ///     English: <c>Remove filter {0}</c>
    /// </summary>
    FilterRemove,

    /// <summary>What a datetime picker says while no date and time is chosen. English: <c>Select a date and time</c></summary>
    DatetimePickerPlaceholder,

    /// <summary>What a range datetime picker says while no range is chosen. English: <c>Select a date and time range</c></summary>
    DatetimePickerRangePlaceholder,

    /// <summary>The accessible name of the button that empties a datetime picker. English: <c>Clear date and time</c></summary>
    DatetimePickerClear,

    /// <summary>The heading over a datetime picker's times, and the label beside its time field. English: <c>Time</c></summary>
    DatetimePickerTime,

    /// <summary>The label beside a range datetime picker's start time. English: <c>Start</c></summary>
    DatetimePickerStart,

    /// <summary>The label beside a range datetime picker's end time. English: <c>End</c></summary>
    DatetimePickerEnd,

    /// <summary>What a range datetime picker says while its end is not after its start. English: <c>End must be after start</c></summary>
    DatetimePickerEndBeforeStart,

    /// <summary>The button that confirms a datetime picker's waiting choice. English: <c>Select</c></summary>
    DatetimePickerSelect,

    /// <summary>
    ///     What a form's list says when something chosen in it — an id, a row's key — is not in the database.
    ///     English: <c>Something chosen here does not exist.</c>
    /// </summary>
    ValidationNotFound,

    /// <summary>
    ///     What a form's list of rows says when two of its rows have the same key.
    ///     English: <c>The same row is in this list twice.</c>
    /// </summary>
    ValidationDuplicateRow,

    /// <summary>
    ///     What a date picker says of a date typed before its earliest, written into its <c>{0}</c>.
    ///     English: <c>Choose a date on or after {0}.</c>
    /// </summary>
    ValidationDateMin,

    /// <summary>
    ///     What a date picker says of a date typed after its latest, written into its <c>{0}</c>.
    ///     English: <c>Choose a date on or before {0}.</c>
    /// </summary>
    ValidationDateMax,

    /// <summary>
    ///     What a date or time picker says of a date or time typed that cannot be picked, written into its <c>{0}</c>.
    ///     English: <c>{0} is not available.</c>
    /// </summary>
    ValidationUnavailable,

    /// <summary>
    ///     What a range picker says of a range shorter than its fewest days, written into its <c>{0}</c>.
    ///     English: <c>Choose a range of at least {0} days.</c>
    /// </summary>
    ValidationRangeMin,

    /// <summary>
    ///     What a range picker says of a range longer than its most days, written into its <c>{0}</c>.
    ///     English: <c>Choose a range of at most {0} days.</c>
    /// </summary>
    ValidationRangeMax,

    /// <summary>
    ///     What a time or datetime picker says of a time typed before its earliest, written into its <c>{0}</c>.
    ///     English: <c>Choose a time at or after {0}.</c>
    /// </summary>
    ValidationTimeMin,

    /// <summary>
    ///     What a time or datetime picker says of a time typed after its latest, written into its <c>{0}</c>.
    ///     English: <c>Choose a time at or before {0}.</c>
    /// </summary>
    ValidationTimeMax,

    /// <summary>
    ///     What a text longer than it may be says: <c>Rules.TooLong(max)</c>, a value object's <c>MaxLength</c> with no message
    ///     of its own, and a save past a text column's length. <c>{0}</c> is the most characters it may hold.
    ///     English: <c>Enter at most {0} characters.</c>
    /// </summary>
    ValidationTooLong,

    /// <summary>
    ///     What a text shorter than a <c>[MinLength]</c> says. <c>{0}</c> is the fewest characters it must hold.
    ///     English: <c>Enter at least {0} characters.</c>
    /// </summary>
    ValidationTooShort,
    /// <summary>
    ///     What an <c>[EmailAddress]</c> says of text that is no email address.
    ///     English: <c>Enter a valid email address.</c>
    /// </summary>
    ValidationEmail,

    /// <summary>What a <c>[Phone]</c> says of text that is no phone number. English: <c>Enter a valid phone number.</c></summary>
    ValidationPhone,
    /// <summary>
    ///     What a <c>[RegularExpression]</c> says of text it does not match.
    ///     English: <c>Enter a value in the expected format.</c>
    /// </summary>
    ValidationPattern,
    /// <summary>
    ///     What a <c>[FileExtensions]</c> says of a file of another kind. <c>{0}</c> lists the extensions it accepts.
    ///     English: <c>Choose a file of type {0}.</c>
    /// </summary>
    ValidationFileType,
    /// <summary>
    ///     The question a form's <c>.ConfirmLeave()</c> asks when it is given none of its own.
    ///     English: <c>Leave without saving?</c>
    /// </summary>
    ConfirmLeaveQuestion,

    /// <summary>A form's button back to its list, in <c>Ui.FormButtons</c>. English: <c>Cancel</c></summary>
    FormButtonsCancel,

    /// <summary>A form's button that saves it, in <c>Ui.FormButtons</c>. English: <c>Save</c></summary>
    FormButtonsSave,

    /// <summary>
    ///     A form's button that deletes its record, in <c>Ui.FormButtons</c>, and the title of the question it asks first.
    ///     English: <c>Delete</c>
    /// </summary>
    FormButtonsRemove,

    /// <summary>A list row's menu item, in <c>Ui.RowActions</c>, that opens the row to be edited. English: <c>Edit</c></summary>
    RowActionsEdit,

    /// <summary>
    ///     A list row's menu item, in <c>Ui.RowActions</c>, that deletes it, and the title of the question it asks first.
    ///     English: <c>Delete</c>
    /// </summary>
    RowActionsRemove,

    /// <summary>
    ///     What the heading of a list's row actions column says to a screen reader, where the page gives it no words.
    ///     English: <c>Actions</c>
    /// </summary>
    RowActionsHeading,

    /// <summary>
    ///     What a delete in <c>Ui.FormButtons</c> or <c>Ui.RowActions</c> asks when it is given no question of its own.
    ///     English: <c>Are you sure you want to delete it?</c>
    /// </summary>
    RemoveQuestion,

    // 232 and 233 were SignOut and SignOutQuestion, a menu item's: never reused.

    /// <summary>
    ///     What a page says, inside the app's layout, at an address no page answers: the built-in not-found page's sentence, and
    ///     <c>Ui.NotFound</c>'s.
    ///     English: <c>The page you requested could not be found.</c>
    /// </summary>
    PageNotFound = 234,

    /// <summary>A list row's menu item, in <c>Ui.RowActions</c>, that opens it to be looked at. English: <c>View</c></summary>
    RowActionsView,

    /// <summary>
    ///     What a select or a pillbox given its rows by <c>.Choices(…)</c> shows while nothing is chosen.
    ///     English: <c>Choose...</c>
    /// </summary>
    SelectChoose,

    /// <summary>
    ///     What a tab of <c>Ui.FormTabs</c> says to a screen reader beside its red count: how many of its fields to correct.
    ///     English: <c>Fields to correct: {0}</c>
    /// </summary>
    FormTabsInvalid,

    /// <summary>
    ///     What a <c>Ui.Chart</c> of lines is called to a screen reader: the start of its drawing's name.
    ///     English: <c>Line chart</c>
    /// </summary>
    ChartLine,

    /// <summary>What a <c>Ui.Chart</c> of areas is called to a screen reader. English: <c>Area chart</c></summary>
    ChartArea,

    /// <summary>What a <c>Ui.Chart</c> of bars is called to a screen reader. English: <c>Bar chart</c></summary>
    ChartBar,

    /// <summary>What a <c>Ui.Chart</c> of points alone is called to a screen reader. English: <c>Scatter chart</c></summary>
    ChartScatter,

    /// <summary>What a <c>Ui.Chart</c> pie is called to a screen reader. English: <c>Pie chart</c></summary>
    ChartPie,

    /// <summary>What a <c>Ui.Chart</c> pie with a hole is called to a screen reader. English: <c>Donut chart</c></summary>
    ChartDonut,

    /// <summary>What a <c>Ui.Chart</c> mixing kinds, or drawing none, is called to a screen reader. English: <c>Chart</c></summary>
    Chart,

    /// <summary>What a <c>Ui.Chart</c>'s name says to a screen reader of a chart with no rows. English: <c>No data.</c></summary>
    ChartNoData,

    /// <summary>
    ///     How many rows a <c>Ui.Chart</c> has, and its first and last row's names, to a screen reader.
    ///     English: <c>{0} data points, {1} to {2}.</c>
    /// </summary>
    ChartDataPoints,

    /// <summary>What a <c>Ui.Chart</c> of one row says of it to a screen reader. English: <c>1 data point, {0}.</c></summary>
    ChartDataPoint,

    /// <summary>
    ///     How many slices a <c>Ui.Chart</c> pie has, and its first and last, to a screen reader.
    ///     English: <c>{0} slices, {1} to {2}.</c>
    /// </summary>
    ChartSlices,

    /// <summary>What a <c>Ui.Chart</c> pie of one slice says of it to a screen reader. English: <c>1 slice, {0}.</c></summary>
    ChartSlice,

    /// <summary>The least and the most value of a <c>Ui.Chart</c>, to a screen reader. English: <c>Values from {0} to {1}.</c></summary>
    ChartValueRange,

    /// <summary>
    ///     The heading of a <c>Ui.Chart</c>'s one series nothing names, in the table of its rows a screen reader reads.
    ///     English: <c>Value</c>
    /// </summary>
    ChartColumnValue,

    /// <summary>
    ///     The heading of a <c>Ui.Chart</c>'s series nothing names, beside others, in the table of its rows.
    ///     English: <c>Series {0}</c>
    /// </summary>
    ChartColumnSeries,

    /// <summary>
    ///     The heading of a <c>Ui.Chart</c>'s row numbers, in the table of its rows, where nothing names a row.
    ///     English: <c>Row</c>
    /// </summary>
    ChartColumnRow,

    /// <summary>The heading of a <c>Ui.Chart</c>'s rows named by a date, in the table of its rows. English: <c>Date</c></summary>
    ChartColumnDate,

    /// <summary>The heading of a <c>Ui.Chart</c>'s rows named by a label, in the table of its rows. English: <c>Label</c></summary>
    ChartColumnLabel,

    /// <summary>
    ///     What a filter badge says after its label when the filter holds two or more names (<c>Ui.Filter.Shown(names)</c>).
    ///     <c>{0}</c> is how many.
    ///     English: <c>{0} selected</c>
    /// </summary>
    FiltersSelectedCount,

    /// <summary>
    ///     A title for the layout's unsaved-changes dialog in the catalog's words, for a layout that titles it:
    ///     <c>Ui.ConfirmLeave.Heading(RaskStrings.Get(RaskString.ConfirmLeaveHeading, "Unsaved changes"))</c>.
    ///     English: <c>Unsaved changes</c>
    /// </summary>
    ConfirmLeaveHeading,

    /// <summary>
    ///     What a range filter's first field says while it is empty (<c>Ui.Filter.Range</c>), and is called to a screen reader.
    ///     English: <c>From</c>
    /// </summary>
    FilterRangeFrom,

    /// <summary>
    ///     What a range filter's second field says while it is empty (<c>Ui.Filter.Range</c>), and is called to a screen reader.
    ///     English: <c>To</c>
    /// </summary>
    FilterRangeTo,

    /// <summary>
    ///     What a range filter's badge says after its label when only its least is set: <c>{0}</c> is the least.
    ///     English: <c>at least {0}</c>
    /// </summary>
    FilterRangeAtLeast,

    /// <summary>
    ///     What a range filter's badge says after its label when only its most is set: <c>{0}</c> is the most.
    ///     English: <c>at most {0}</c>
    /// </summary>
    FilterRangeAtMost,

    /// <summary>
    ///     What a range filter's badge says after its label when both ends are set: <c>{0}</c> the least, <c>{1}</c> the most.
    ///     English: <c>{0} – {1}</c>
    /// </summary>
    FilterRangeBetween,

    /// <summary>
    ///     The accessible name of a toast's close control (<c>Ui.Toast</c>), which shows only a cross.
    ///     English: <c>Close notification</c>
    /// </summary>
    ToastClose,

    /// <summary>
    ///     What a number below a value object's least says (<c>Number(Min: …)</c>, <c>Integer(Min: …)</c>). <c>{0}</c> is the
    ///     least.
    ///     English: <c>Enter {0} or more.</c>
    /// </summary>
    ValidationNumberMin,

    /// <summary>
    ///     What a number above a value object's greatest says (<c>Number(Max: …)</c>, <c>Integer(Max: …)</c>). <c>{0}</c> is the
    ///     greatest.
    ///     English: <c>Enter {0} or less.</c>
    /// </summary>
    ValidationNumberMax,

    /// <summary>
    ///     What a number with more decimal places than a value object's <c>Number(Scale: …)</c> says. <c>{0}</c> is the most.
    ///     English: <c>Enter at most {0} decimal places.</c>
    /// </summary>
    ValidationDecimals,

    /// <summary>
    ///     What a range's end before its start says (<c>Range(Start, End)</c>). <c>{0}</c> is the start.
    ///     English: <c>It cannot be before the start, {0}.</c>
    /// </summary>
    ValidationRangeNotBefore,

    /// <summary>
    ///     What a strict range's end not after its start says (<c>Range(Start, End, Strict: true)</c>). <c>{0}</c> is the start.
    ///     English: <c>It must be after the start, {0}.</c>
    /// </summary>
    ValidationRangeAfter,

    /// <summary>
    ///     The badge beside the label of a field that must be filled (<c>Ui.Field</c>, a control's <c>Label</c>).
    ///     English: <c>Required</c>
    /// </summary>
    FieldRequired,

    /// <summary>
    ///     What a save over an aggregate somebody else saved since it was read says, about the whole form (<c>Find(id,
    ///     version)</c>, <c>Update</c>, <c>Save()</c>).
    ///     English: <c>Someone else changed this in the meantime. Reload it and try again.</c>
    /// </summary>
    ValidationChangedSince,
    /// <summary>What a table cell bound to a <c>bool</c> that is true says (<c>Ui.TableCell.For</c>). English: <c>Yes</c></summary>
    TableCellYes,

    /// <summary>What a table cell bound to a <c>bool</c> that is false says (<c>Ui.TableCell.For</c>). English: <c>No</c></summary>
    TableCellNo,

    /// <summary>
    ///     What a value object declared from <c>Url</c> says of text that is no absolute http or https address.
    ///     English: <c>Enter a valid http or https address.</c>
    /// </summary>
    ValidationWebAddress,
    /// <summary>
    ///     What a number with more digits than its decimal column's precision and scale allow says, as a save is refused.
    ///     <c>{0}</c> is the most digits in total, and <c>{1}</c> the most of them after the decimal point.
    ///     English: <c>Enter at most {0} digits, at most {1} of them after the decimal point.</c>
    /// </summary>
    ValidationDigits,

    /// <summary>
    ///     What a form over a query (<c>Ui.Form.Model(query)</c>) shows for a record that is not there any more. Its value is
    ///     pinned: 275, 276, 278 and 279 were the retired aggregate editor's.
    ///     English: <c>It is not there any more.</c>
    /// </summary>
    EditorNotFound = 277,

    /// <summary>
    ///     The Clear beside a field whose value may be taken away rather than kept (<c>Change&lt;T&gt;</c>,
    ///     <c>Ui.Field.Bind</c>).
    ///     English: <c>Clear</c>
    /// </summary>
    ChangeClear = 280,

    /// <summary>
    ///     What a bound file field says of a file larger than it takes (<c>Ui.Field.Bind</c> over an <c>Upload</c>).
    ///     English: <c>The file is too large.</c>
    /// </summary>
    FileTooLarge,

    /// <summary>
    ///     What a select or a pillbox given <c>.NoneMeansAll()</c> shows while nothing is chosen: a filter that holds nothing is
    ///     in force for every row.
    ///     English: <c>All</c>
    /// </summary>
    SelectAll,

    /// <summary>What an empty file says (<c>FileValue</c>). English: <c>The file is empty.</c></summary>
    ValidationFileEmpty,

    /// <summary>
    ///     What a file larger than a value object's <c>FileValue(MaxSize: …)</c> says. <c>{0}</c> is the most it may be (<c>10
    ///     MB</c>).
    ///     English: <c>The file may be at most {0}.</c>
    /// </summary>
    ValidationFileTooLarge,

    /// <summary>
    ///     What a file whose bytes are not of the type its name says says (<c>FileValue</c>). <c>{0}</c> is that type
    ///     (<c>.pdf</c>).
    ///     English: <c>The file's content is not a {0} file.</c>
    /// </summary>
    ValidationFileContent,

    /// <summary>
    ///     What a write over a row somebody else deleted since it was read says, about the whole form (an operation's entry at a
    ///     version, the editor dialog's delete).
    ///     English: <c>Someone else deleted this in the meantime.</c>
    /// </summary>
    ValidationDeletedSince,

    /// <summary>
    ///     What a unique index says when there is no sentence to name the row the value collided with — another tenant's, or one
    ///     that cannot be read (Rask.Data).
    ///     English: <c>This is already taken.</c>
    /// </summary>
    ValidationTaken,

    /// <summary>
    ///     What a delete refused by a table the model does not map says: there are no names to say (Rask.Data). It ends with what
    ///     to do next, as <see cref="ValidationInUseBy" /> does.
    ///     English: <c>This is still in use, so it cannot be deleted. Delete or change what refers to it first.</c>
    /// </summary>
    ValidationInUse,

    /// <summary>
    ///     What a reference says when the row it names is not there — "No such vehicle." — its <c>{0}</c> the referenced
    ///     aggregate's name (Rask.Data).
    ///     English: <c>No such {0}.</c>
    /// </summary>
    ValidationNoSuch,

    /// <summary>
    ///     What the log says of a key no row has — <c>Find(id)</c> — "No such vehicle: 42.", its <c>{0}</c> the aggregate's name
    ///     and <c>{1}</c> the key (Rask.Data). A reader is told <see cref="ValidationNoSuch" />, with no key.
    ///     English: <c>No such {0}: {1}.</c>
    /// </summary>
    NoSuchKey,

    /// <summary>
    ///     What a currency code ISO 4217 does not have says (<c>Currency.Of</c>). <c>{0}</c> is the code as given.
    ///     English: <c>"{0}" is no ISO 4217 currency code.</c>
    /// </summary>
    MoneyCurrencyUnknown,

    /// <summary>
    ///     What a country code ISO 3166-1 does not have says (<c>Country.Of</c>). <c>{0}</c> is the code as given.
    ///     English: <c>"{0}" is no ISO 3166-1 country code.</c>
    /// </summary>
    MoneyCountryUnknown,

    /// <summary>
    ///     What a net and a gross the VAT rate does not join says (<c>Pricing.FromBoth</c>). <c>{0}</c> is the net, <c>{1}</c>
    ///     the gross, <c>{2}</c> the rate in percent.
    ///     English: <c>The net {0} and the gross {1} do not agree at {2}% VAT.</c>
    /// </summary>
    MoneyPricingRate,

    /// <summary>
    ///     What a net above the gross, or of the other sign, says (<c>Pricing.FromBoth</c>). <c>{0}</c> is the net, <c>{1}</c>
    ///     the gross.
    ///     English: <c>The net {0} does not fit the gross {1}.</c>
    /// </summary>
    MoneyPricingNet,

    /// <summary>
    ///     What two amounts of two currencies counted together say (<c>Money</c>). <c>{0}</c> and <c>{1}</c> are the codes.
    ///     English: <c>{0} and {1} cannot be counted together.</c>
    /// </summary>
    MoneyCurrencyMismatch,

    /// <summary>
    ///     What a sign-in name another account holds says, under the <c>Name</c> field (<c>User.Create</c>, <c>User.Update</c> of
    ///     an app's <c>IUser</c>; Rask.Auth).
    ///     English: <c>Another account already signs in with this name.</c>
    /// </summary>
    AccountNameTaken,

    /// <summary>
    ///     What an email address another account holds says, under the <c>Name</c> field (<c>User.Create</c>, <c>User.Update</c>
    ///     of an app's <c>IUser</c>; Rask.Auth).
    ///     English: <c>Another account already signs in with this email address.</c>
    /// </summary>
    AccountEmailTaken,

    /// <summary>
    ///     What a sign-in that is no email address says, under the <c>Name</c> field (Rask.Auth).
    ///     English: <c>Enter a valid email address.</c>
    /// </summary>
    AccountEmailInvalid,

    /// <summary>
    ///     What a blank or too long sign-in name says (Rask.Auth). <c>{0}</c> is the longest it may be.
    ///     English: <c>A name is 1 to {0} characters.</c>
    /// </summary>
    AccountNameLength,

    /// <summary>
    ///     What a too short password says (Rask.Auth). <c>{0}</c> is the fewest characters it may have.
    ///     English: <c>Passwords must be at least {0} characters.</c>
    /// </summary>
    AccountPasswordTooShort,

    /// <summary>
    ///     What a password too long for bcrypt says (Rask.Auth). <c>{0}</c> is the most bytes it may have.
    ///     English: <c>Passwords must be at most {0} bytes.</c>
    /// </summary>
    AccountPasswordTooLong,

    /// <summary>
    ///     What a form over a record says when the record was saved by someone else while the reader was changing it
    ///     (<c>Ui.Form.Model(query)</c>): "Someone changed this meanwhile." Their own input is kept.
    ///     English: <c>Someone changed this meanwhile.</c>
    /// </summary>
    FormChangedMeanwhile,

    /// <summary>
    ///     The button beside <see cref="FormChangedMeanwhile" /> that drops the reader's input for the record as stored now.
    ///     English: <c>Reload</c>
    /// </summary>
    FormReload,

    /// <summary>
    ///     What a write to an archived record says (one whose <c>ArchivedAt</c> is set): "Archived — read only."
    ///     English: <c>Archived — read only.</c>
    /// </summary>
    ArchivedReadOnly = 310,

    /// <summary>
    ///     What signing in to an archived tenant's account says (Rask.Auth): "The account is archived."
    ///     English: <c>The account is archived.</c>
    /// </summary>
    TenantArchived = 311,

    /// <summary>
    ///     The banner over every page of an archived tenant an administrator entered: "Archived account — read only".
    ///     English: <c>Archived account — read only</c>
    /// </summary>
    TenantArchivedBanner = 312,

    /// <summary>A list row's archive item (<c>Ui.RowActions</c>): "Archive". English: <c>Archive</c></summary>
    RowActionsArchive = 313,

    /// <summary>A list row's restore item (<c>Ui.RowActions</c>): "Restore". English: <c>Restore</c></summary>
    RowActionsRestore = 314,

    /// <summary>
    ///     What the archive item asks first: "Archive it? It is kept, read only, and can be restored."
    ///     English: <c>Archive it? It is kept, read only, and can be restored.</c>
    /// </summary>
    ArchiveQuestion = 315,

    /// <summary>What the restore item asks first: "Restore it?" English: <c>Restore it?</c></summary>
    RestoreQuestion = 316,

    /// <summary>A list's filter that shows the archived rows (<c>Ui.Filter.Archived</c>): "Archived". English: <c>Archived</c></summary>
    FilterArchived = 317,

    /// <summary>
    ///     What a value object declared from <c>TaxNumber</c> says of text that is no tax number. <c>{0}</c> is an example of
    ///     one.
    ///     English: <c>Enter a valid tax number, e.g. {0}.</c>
    /// </summary>
    ValidationTaxNumber = 325,

    /// <summary>
    ///     What a value object declared from <c>Iban</c> says of text that is no IBAN. <c>{0}</c> is an example of one.
    ///     English: <c>Enter a valid IBAN, e.g. {0}.</c>
    /// </summary>
    ValidationIban = 326,

    /// <summary>
    ///     What a unique index on a <c>Name</c> says with no sentence of its own: "A yard with this name already exists.", its
    ///     <c>{0}</c> the type's name (Rask.Data).
    ///     English: <c>A {0} with this name already exists.</c>
    /// </summary>
    ValidationNameTaken = 318,

    /// <summary>
    ///     What a unique index on any other member says with no sentence of its own: "A supplier with this tax number already
    ///     exists.", its <c>{0}</c> the member's name and <c>{1}</c> the type's (Rask.Data).
    ///     English: <c>A {1} with this {0} already exists.</c>
    /// </summary>
    ValidationValueTaken = 319,

    /// <summary>
    ///     What a unique index on a reference says with no sentence of its own: "The key already belongs to another door.",
    ///     its <c>{0}</c> the referenced row's name and <c>{1}</c> the aggregate holding the reference (Rask.Data).
    ///     English: <c>The {0} already belongs to another {1}.</c>
    /// </summary>
    ValidationTakenByAnother = 320,

    /// <summary>
    ///     What a delete the database refuses says when nothing worded it: "The driver cannot be deleted: a delivery note refers
    ///     to it. Delete or change that delivery note first." — what to do next included — its <c>{0}</c> the deleted type's name
    ///     and <c>{1}</c> the referencing one's (Rask.Data).
    ///     English: <c>The {0} cannot be deleted: a {1} refers to it. Delete or change that {1} first.</c>
    /// </summary>
    ValidationInUseBy = 321,

    /// <summary>
    ///     What a phone number says that carries its national prefix after its calling code (<c>+36 06 30…</c>). <c>{0}</c> is
    ///     the calling code, <c>{1}</c> the national prefix, <c>{2}</c> the number as it is meant. Its value is pinned: 310 to
    ///     326 are claimed by keys other branches add alongside it.
    ///     English: <c>Leave out the national prefix {1} after +{0}: {2}.</c>
    /// </summary>
    PhoneNationalPrefixAfterCountryCode = 327,

    /// <summary>
    ///     What a value a code does not declare says (<c>PackageType.Create(9)</c> of a <c>Rask.Values.Code</c>, or a save writing
    ///     one a column held). <c>{0}</c> is the value as stored.
    ///     English: <c>"{0}" is not one of the values.</c>
    /// </summary>
    ValidationCodeUnknown = 331,

    /// <summary>
    ///     What a save writing a <c>[Retired]</c> value of a code to a row that did not hold it says. <c>{0}</c> is the value's
    ///     name.
    ///     English: <c>{0} is no longer in use.</c>
    /// </summary>
    ValidationCodeRetired = 332,

    /// <summary>
    ///     What a field says once its × was clicked: the stored value is taken away when the form is saved (an operation's
    ///     nullable <c>Secret</c> or <c>Attachment</c>, <c>Ui.Input.Bind</c>).
    ///     English: <c>Cleared on save</c>
    /// </summary>
    ClearedOnSave = 333,

    /// <summary>The link beside <see cref="ClearedOnSave" /> that keeps the stored value after all. English: <c>Undo</c></summary>
    ClearUndo = 334,

    /// <summary>
    ///     What an exclusive range — a range saying <c>Exclusive</c> — says when a save overlaps another row's: "This period
    ///     overlaps another one." (Rask.Data).
    ///     English: <c>This period overlaps another one.</c>
    /// </summary>
    ValidationOverlaps = 328,

    /// <summary>
    ///     What an exclusive range says when a save overlaps a row the save can name: "This period overlaps Ada, 3/1/2026 –
    ///     3/10/2026.", its <c>{0}</c> the other row's title and <c>{1}</c> its period (Rask.Data).
    ///     English: <c>This period overlaps {0}, {1}.</c>
    /// </summary>
    ValidationOverlapsWith = 329,

    /// <summary>
    ///     A range with no end, as <c>Format.Value</c> writes it: "3/1/2026 – open-ended", its <c>{0}</c> the start.
    ///     English: <c>{0} – open-ended</c>
    /// </summary>
    RangeOpenEnded = 330,

    /// <summary>
    ///     What the person is told, in a toast, when they pressed something on a page that changed before the press arrived — the
    ///     row, the toast or the item it was on is gone or was replaced — and so nothing ran.
    ///     English: <c>This changed meanwhile.</c>
    /// </summary>
    HandlerChangedMeanwhile = 335,

    /// <summary>
    ///     What a tag Unicode CLDR has no culture of says (<c>Culture.Of</c>). <c>{0}</c> is the tag as given.
    ///     English: <c>"{0}" is no culture Unicode CLDR has data for.</c>
    /// </summary>
    CultureUnknown = 336,

    /// <summary>
    ///     What a write from a page says when someone saved the record since the page showed it, and the page has read it again:
    ///     "Someone changed this meanwhile. We reloaded it — review it and try again." (Rask.Data).
    ///     English: <c>Someone changed this meanwhile. We reloaded it — review it and try again.</c>
    /// </summary>
    ChangedMeanwhileReread = 391,

    /// <summary>
    ///     What a delete from a page says when someone deleted the record already; the page has read it again: "Someone deleted
    ///     this in the meantime." (Rask.Data).
    ///     English: <c>Someone deleted this in the meantime.</c>
    /// </summary>
    DeletedAlready = 392,

    /// <summary>
    ///     What a change from a page says when someone deleted the record meanwhile; the page has read it again: "Someone deleted
    ///     this meanwhile." (Rask.Data).
    ///     English: <c>Someone deleted this meanwhile.</c>
    /// </summary>
    DeletedMeanwhile = 393,

    /// <summary>
    ///     The accessible name of the cross that takes one answer off a combobox of several. English: <c>Remove {0}</c>
    /// </summary>
    ComboboxChipRemove = 394,

    /// <summary>What a breadcrumb's landmark is called to assistive tech. English: <c>breadcrumb</c></summary>
    BreadcrumbNavigation = 400,

    /// <summary>What the dots of a shortened breadcrumb say to assistive tech. English: <c>More</c></summary>
    BreadcrumbMore = 401,

    /// <summary>What a row of pages' landmark is called to assistive tech. English: <c>pagination</c></summary>
    PaginationNavigation = 402,

    /// <summary>The words on a row of pages' step back. English: <c>Previous</c></summary>
    PaginationPreviousText = 403,

    /// <summary>The words on a row of pages' step forward. English: <c>Next</c></summary>
    PaginationNextText = 404,

    /// <summary>The step back's accessible name in a row of pages. English: <c>Go to previous page</c></summary>
    PaginationPreviousLabel = 405,

    /// <summary>The step forward's accessible name in a row of pages. English: <c>Go to next page</c></summary>
    PaginationNextLabel = 406,

    /// <summary>What the dots of a row of pages stand for. English: <c>More pages</c></summary>
    PaginationMore = 407,

    /// <summary>What adding a passkey on a device that has one says (Rask.Auth). English: <c>This device already has a passkey.</c></summary>
    PasskeyAlreadyAdded = 409,

    /// <summary>What a sidebar shown over the page on a phone is called to a screen reader. English: <c>Sidebar</c></summary>
    SidebarName = 410,

    /// <summary>What a list of commands over the page is called to a screen reader. English: <c>Command Palette</c></summary>
    CommandName = 411,

    /// <summary>What a list of commands over the page is for, to a screen reader. English: <c>Search for a command to run...</c></summary>
    CommandDescription = 412,

    /// <summary>What the place toasts are shown in is called to a screen reader. English: <c>Notifications</c></summary>
    ToastRegion = 420,

    /// <summary>The accessible name of a code block's button that copies the code. English: <c>Copy</c></summary>
    CodeBlockCopy = 430,

    /// <summary>What that button is called, and a screen reader is told, once it has copied. English: <c>Copied</c></summary>
    CodeBlockCopied = 431,

    /// <summary>What a screen reader calls the messages of a chat. English: <c>Messages</c></summary>
    Messages = 432,

    /// <summary>The accessible name of the button that goes to the last message. English: <c>Scroll to end</c></summary>
    MessagesToEnd = 433,

    /// <summary>The accessible name of the button that goes to the first message. English: <c>Scroll to start</c></summary>
    MessagesToStart = 434,

    /// <summary>Which question of a questionnaire is shown, and of how many. English: <c>Question {0} of {1}</c></summary>
    QuestionnaireProgress = 435,

    /// <summary>What that line is called to a screen reader. English: <c>Questionnaire progress</c></summary>
    QuestionnaireProgressName = 436,

    /// <summary>What is said under a question that is left without the answer it needs. English: <c>Choose an answer to continue.</c></summary>
    QuestionnaireRequired = 437,

    /// <summary>What is said under a question that may be skipped and was neither answered nor skipped. English: <c>Choose an answer or skip this question.</c></summary>
    QuestionnaireOptional = 438,

    /// <summary>The button that goes on without an answer. English: <c>Skip</c></summary>
    QuestionnaireSkip = 439,

    /// <summary>The button that sends a questionnaire. English: <c>Submit</c></summary>
    QuestionnaireSubmit = 440,

    /// <summary>The words a screen reader says while a list's rows are read. English: <c>Loading…</c></summary>
    TableReading = 441,

    /// <summary>What stands in a list that could not be read. English: <c>The list could not be read.</c></summary>
    TableFailed = 442,

    /// <summary>The button that reads a list again after it failed. English: <c>Try again</c></summary>
    TableRetry = 443,

    /// <summary>What stands in a list that is empty while a filter is in force. English: <c>Nothing matches the filters.</c></summary>
    TableNoMatch = 444,

    /// <summary>The first-page control's accessible name in a row of pages. English: <c>Go to first page</c></summary>
    PaginationFirstLabel = 445,

    /// <summary>The last-page control's accessible name in a row of pages. English: <c>Go to last page</c></summary>
    PaginationLastLabel = 446,

    /// <summary>What a screen reader calls the press that lets a filter go. English: <c>Remove filter</c></summary>
    FilterLetGo = 447,

    /// <summary>A row's delete item in its menu. English: <c>Delete</c></summary>
    ActionDelete = 449,

    /// <summary>The question asked before a row is deleted, naming the row. English: <c>Delete {0}?</c></summary>
    DeleteQuestion = 450,

    /// <summary>The button that opens a day field's calendar. English: <c>Calendar</c></summary>
    DateOpen = 451,

    /// <summary>What a period field says while it holds none. English: <c>Choose a period…</c></summary>
    DateRangePlaceholder = 452,

    /// <summary>A period preset. English: <c>Today</c></summary>
    DateToday = 453,

    /// <summary>A period preset. English: <c>Yesterday</c></summary>
    DateYesterday = 454,

    /// <summary>A period preset. English: <c>This week</c></summary>
    DateThisWeek = 455,

    /// <summary>A period preset. English: <c>This month</c></summary>
    DateThisMonth = 456,

    /// <summary>A period preset. English: <c>Last month</c></summary>
    DateLastMonth = 457,

    /// <summary>The button that empties a period. English: <c>Clear</c></summary>
    DateClear = 458,
}
