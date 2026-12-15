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
    /// <summary>The previous-month control's accessible name in a date picker.</summary>
    PickerPreviousMonth,

    /// <summary>The next-month control's accessible name in a date picker.</summary>
    PickerNextMonth,

    /// <summary>The hour column's label in a time picker.</summary>
    PickerHour,

    /// <summary>The minute column's label in a time picker.</summary>
    PickerMinute,

    /// <summary>The seconds column's label in a time picker.</summary>
    PickerSecond,

    /// <summary>The clear (×) control's accessible name in a picker.</summary>
    PickerClear,

    /// <summary>The heading of the built-in not-found page, and the title of its tab.</summary>
    NotFoundTitle,

    /// <summary>The sentence of the built-in not-found page, with the path that was asked for written into its <c>{0}</c>.</summary>
    NotFoundBody,

    /// <summary>The link back to the home page on the built-in not-found page.</summary>
    NotFoundBackHome,

    /// <summary>The heading of the built-in error page.</summary>
    ErrorHeading,

    /// <summary>The retry control on the built-in error page.</summary>
    ErrorTryAgain,

    /// <summary>The reload control on the built-in error page.</summary>
    ErrorReload,

    /// <summary>The counted pager's summary: the first result shown, the last, and how many there are.</summary>
    PaginationSummary,

    /// <summary>The previous-page control's accessible name in a counted pager.</summary>
    PaginationPrevious,

    /// <summary>The next-page control's accessible name in a counted pager.</summary>
    PaginationNext,

    /// <summary>The accessible name of the calendar's shortcut back to today.</summary>
    CalendarToday,

    /// <summary>What a date picker says while no date is chosen.</summary>
    DatePickerPlaceholder,

    /// <summary>What a range date picker says while no range is chosen.</summary>
    DatePickerRangePlaceholder,

    /// <summary>The button that confirms a date picker's waiting choice.</summary>
    DatePickerConfirm,

    /// <summary>The button that drops a date picker's waiting choice.</summary>
    DatePickerCancel,

    /// <summary>The month part's accessible name in a typed date.</summary>
    DatePickerMonth,

    /// <summary>The day part's accessible name in a typed date.</summary>
    DatePickerDay,

    /// <summary>The year part's accessible name in a typed date.</summary>
    DatePickerYear,

    /// <summary>What the month part of a typed date shows while empty.</summary>
    DatePickerMonthPlaceholder,

    /// <summary>What the day part of a typed date shows while empty.</summary>
    DatePickerDayPlaceholder,

    /// <summary>What the year part of a typed date shows while empty.</summary>
    DatePickerYearPlaceholder,

    /// <summary>The date range preset for today.</summary>
    DateRangePresetToday,

    /// <summary>The date range preset for yesterday.</summary>
    DateRangePresetYesterday,

    /// <summary>The date range preset for this week.</summary>
    DateRangePresetThisWeek,

    /// <summary>The date range preset for last week.</summary>
    DateRangePresetLastWeek,

    /// <summary>The date range preset for the last seven days.</summary>
    DateRangePresetLast7Days,

    /// <summary>The date range preset for this month.</summary>
    DateRangePresetThisMonth,

    /// <summary>The date range preset for last month.</summary>
    DateRangePresetLastMonth,

    /// <summary>The date range preset for this quarter.</summary>
    DateRangePresetThisQuarter,

    /// <summary>The date range preset for last quarter.</summary>
    DateRangePresetLastQuarter,

    /// <summary>The date range preset for this year.</summary>
    DateRangePresetThisYear,

    /// <summary>The date range preset for last year.</summary>
    DateRangePresetLastYear,

    /// <summary>The date range preset for the last fourteen days.</summary>
    DateRangePresetLast14Days,

    /// <summary>The date range preset for the last thirty days.</summary>
    DateRangePresetLast30Days,

    /// <summary>The date range preset for the last three months.</summary>
    DateRangePresetLast3Months,

    /// <summary>The date range preset for the last six months.</summary>
    DateRangePresetLast6Months,

    /// <summary>The date range preset from the first of the year to today.</summary>
    DateRangePresetYearToDate,

    /// <summary>The date range preset for tomorrow.</summary>
    DateRangePresetTomorrow,

    /// <summary>The date range preset for next week.</summary>
    DateRangePresetNextWeek,

    /// <summary>The date range preset for the next seven days.</summary>
    DateRangePresetNext7Days,

    /// <summary>The date range preset for next month.</summary>
    DateRangePresetNextMonth,

    /// <summary>The date range preset for next quarter.</summary>
    DateRangePresetNextQuarter,

    /// <summary>The date range preset for next year.</summary>
    DateRangePresetNextYear,

    /// <summary>The date range preset for the next fourteen days.</summary>
    DateRangePresetNext14Days,

    /// <summary>The date range preset for the next thirty days.</summary>
    DateRangePresetNext30Days,

    /// <summary>The date range preset for the next three months.</summary>
    DateRangePresetNext3Months,

    /// <summary>The date range preset for the next six months.</summary>
    DateRangePresetNext6Months,

    /// <summary>The date range preset with no start.</summary>
    DateRangePresetAllTime,

    /// <summary>The date range preset for a range picked by hand.</summary>
    DateRangePresetCustom,

    /// <summary>What a select's list says while its options load.</summary>
    SelectLoading,

    /// <summary>What a select's list says when nothing matches.</summary>
    SelectEmpty,

    /// <summary>What a select's search box shows while empty.</summary>
    SelectSearchPlaceholder,

    /// <summary>The accessible name of the control that empties a select's search box.</summary>
    SelectSearchClear,

    /// <summary>The accessible name of the control that clears a select's choice.</summary>
    SelectClear,

    /// <summary>The word after the count when a select holds several choices: "3 selected".</summary>
    SelectSelectedSuffix,

    /// <summary>What a time picker says while no time is chosen.</summary>
    TimePickerPlaceholder,

    /// <summary>The accessible name of the morning-or-afternoon part of a typed time.</summary>
    TimePickerMeridiem,

    /// <summary>What the hour part of a typed time shows while empty.</summary>
    TimePickerHourPlaceholder,

    /// <summary>What the minute part of a typed time shows while empty.</summary>
    TimePickerMinutePlaceholder,

    /// <summary>The accessible name of the rich text editor's box.</summary>
    EditorLabel,

    /// <summary>The accessible name of the editor's toolbar.</summary>
    EditorToolbar,

    /// <summary>The tooltip of the editor's bold button.</summary>
    EditorBold,

    /// <summary>The tooltip of the editor's italic button.</summary>
    EditorItalic,

    /// <summary>The tooltip of the editor's strikethrough button.</summary>
    EditorStrike,

    /// <summary>The tooltip of the editor's underline button.</summary>
    EditorUnderline,

    /// <summary>The tooltip of the editor's bullet list button.</summary>
    EditorBullet,

    /// <summary>The tooltip of the editor's ordered list button.</summary>
    EditorOrdered,

    /// <summary>The tooltip of the editor's blockquote button.</summary>
    EditorBlockquote,

    /// <summary>The tooltip of the editor's code button.</summary>
    EditorCode,

    /// <summary>The tooltip of the editor's highlight button.</summary>
    EditorHighlight,

    /// <summary>The tooltip of the editor's subscript button.</summary>
    EditorSubscript,

    /// <summary>The tooltip of the editor's superscript button.</summary>
    EditorSuperscript,

    /// <summary>The tooltip of the editor's undo button.</summary>
    EditorUndo,

    /// <summary>The tooltip of the editor's redo button.</summary>
    EditorRedo,

    /// <summary>The tooltip of the editor's link button, and the name of the control that inserts the link.</summary>
    EditorLink,

    /// <summary>The accessible name of the control that removes a link in the editor.</summary>
    EditorUnlink,

    /// <summary>The tooltip of the editor's alignment select.</summary>
    EditorAlign,

    /// <summary>The editor's left alignment option.</summary>
    EditorAlignLeft,

    /// <summary>The editor's center alignment option.</summary>
    EditorAlignCenter,

    /// <summary>The editor's right alignment option.</summary>
    EditorAlignRight,

    /// <summary>The tooltip and the list name of the editor's heading select.</summary>
    EditorHeading,

    /// <summary>The editor's plain text option in the heading select.</summary>
    EditorHeadingText,

    /// <summary>The editor's first-level heading option.</summary>
    EditorHeading1,

    /// <summary>The editor's second-level heading option.</summary>
    EditorHeading2,

    /// <summary>The editor's third-level heading option.</summary>
    EditorHeading3,

    /// <summary>The accessible name of an input's clear control.</summary>
    InputClear,

    /// <summary>The accessible name of an input's copy control.</summary>
    InputCopy,

    /// <summary>The accessible name of a password input's reveal control.</summary>
    InputTogglePassword,

    /// <summary>The button of a file input that takes one file.</summary>
    InputChooseFile,

    /// <summary>The button of a file input that takes several files.</summary>
    InputChooseFiles,

    /// <summary>What a file input says while it holds no file.</summary>
    InputNoFile,

    /// <summary>The accessible name of a modal's close control.</summary>
    ModalClose,

    /// <summary>The button of the leave dialog that keeps the reader on the page.</summary>
    ConfirmLeaveStay,

    /// <summary>The button of the leave dialog that leaves the page.</summary>
    ConfirmLeaveLeave,

    /// <summary>The accessible name of one cell of a one-time code: its place, and how many cells there are.</summary>
    OtpCharacter,

    /// <summary>What a range slider's first thumb says its value is.</summary>
    SliderRangeStart,

    /// <summary>What a range slider's second thumb says its value is.</summary>
    SliderRangeEnd,

    /// <summary>The accessible name of the control that opens, closes or collapses the sidebar.</summary>
    SidebarToggle,

    /// <summary>The accessible name of the sidebar's search box when it has no placeholder.</summary>
    SidebarSearch,

    /// <summary>What a command palette says when nothing matches.</summary>
    CommandEmpty,

    /// <summary>The accessible name of the control that removes a file from an upload's list.</summary>
    FileItemRemove,

    /// <summary>What a field that must be filled says when it is left empty and its type has no words of its own.</summary>
    ValidationRequired,

    /// <summary>What a whole-number field says of text that is no whole number: a fraction, a lone minus.</summary>
    ValidationWholeNumber,

    /// <summary>What a number field says of text that is no number.</summary>
    ValidationNumber,

    /// <summary>What a number field says of a number its type cannot hold, too large or too small.</summary>
    ValidationNumberRange,

    /// <summary>What a date field says of a date half typed or one that does not exist.</summary>
    ValidationDate,

    /// <summary>What a time field says of a time half typed or one that does not exist.</summary>
    ValidationTime,

    /// <summary>What the person is told when a form's save threw: in a toast, or in the form's own messages.</summary>
    FormSaveFailed,

    /// <summary>
    ///     What the error page says in place of the exception, with the reference the log line carries
    ///     written into its <c>{0}</c>.
    /// </summary>
    ErrorReference,

    /// <summary>
    ///     What the person is told, in a toast, when a handler of theirs — a click, a change — threw and
    ///     no boundary of the app's own was there to take it.
    /// </summary>
    HandlerFailed,

    /// <summary>The title of the tab while the error page stands in for the whole app.</summary>
    ErrorTitle,
    /// <summary>The accessible name of the button that opens a color picker while no color is chosen.</summary>
    ColorPickerOpen,

    /// <summary>The accessible name of the button that opens a color picker, with the chosen color written into its <c>{0}</c>.</summary>
    ColorPickerOpenWith,

    /// <summary>The accessible name of the field a color is typed into.</summary>
    ColorPickerInput,

    /// <summary>What a color picker's field shows while empty, in every format but hex.</summary>
    ColorPickerPlaceholder,

    /// <summary>The accessible name of the area a color is dragged out of.</summary>
    ColorPickerArea,

    /// <summary>What kind of control the area of a color picker says it is.</summary>
    ColorPickerAreaRole,

    /// <summary>Where the area's thumb stands, the saturation in its <c>{0}</c> and the brightness in its <c>{1}</c>.</summary>
    ColorPickerAreaValue,

    /// <summary>The accessible name of a color picker's hue slider.</summary>
    ColorPickerHue,

    /// <summary>The accessible name of a color picker's alpha slider.</summary>
    ColorPickerOpacity,

    /// <summary>The accessible name of the field inside a color picker's popover.</summary>
    ColorPickerValue,

    /// <summary>The accessible name of a color picker's palette.</summary>
    ColorPickerSwatches,

    /// <summary>What is announced when a swatch is picked, its name in the <c>{0}</c>.</summary>
    ColorPickerSelected,

    /// <summary>The accessible name of the button that picks a color from anywhere on the screen.</summary>
    ColorPickerDropper,

    /// <summary>The accessible name of the button that empties a color picker.</summary>
    ColorPickerClear,

    /// <summary>The button that closes a color picker's sheet and keeps the color it opened with.</summary>
    ColorPickerCancel,

    /// <summary>The button that takes the color a color picker's sheet shows.</summary>
    ColorPickerSelect,

    /// <summary>What a color field says of text that is no color.</summary>
    ValidationColor,

    /// <summary>The name of the red swatch of a color picker's default palette.</summary>
    ColorSwatchRed,

    /// <summary>The name of the orange swatch of a color picker's default palette.</summary>
    ColorSwatchOrange,

    /// <summary>The name of the amber swatch of a color picker's default palette.</summary>
    ColorSwatchAmber,

    /// <summary>The name of the yellow swatch of a color picker's default palette.</summary>
    ColorSwatchYellow,

    /// <summary>The name of the green swatch of a color picker's default palette.</summary>
    ColorSwatchGreen,

    /// <summary>The name of the teal swatch of a color picker's default palette.</summary>
    ColorSwatchTeal,

    /// <summary>The name of the sky swatch of a color picker's default palette.</summary>
    ColorSwatchSky,

    /// <summary>The name of the indigo swatch of a color picker's default palette.</summary>
    ColorSwatchIndigo,

    /// <summary>The name of the purple swatch of a color picker's default palette.</summary>
    ColorSwatchPurple,

    /// <summary>The name of the pink swatch of a color picker's default palette.</summary>
    ColorSwatchPink,

    /// <summary>The name of the rose swatch of a color picker's default palette.</summary>
    ColorSwatchRose,

    /// <summary>The name of the orange light swatch of a color picker's default palette.</summary>
    ColorSwatchOrangeLight,

    /// <summary>The name of the amber light swatch of a color picker's default palette.</summary>
    ColorSwatchAmberLight,

    /// <summary>The name of the lime swatch of a color picker's default palette.</summary>
    ColorSwatchLime,

    /// <summary>The name of the emerald swatch of a color picker's default palette.</summary>
    ColorSwatchEmerald,

    /// <summary>The name of the cyan swatch of a color picker's default palette.</summary>
    ColorSwatchCyan,

    /// <summary>The name of the indigo light swatch of a color picker's default palette.</summary>
    ColorSwatchIndigoLight,

    /// <summary>The name of the violet light swatch of a color picker's default palette.</summary>
    ColorSwatchVioletLight,

    /// <summary>The name of the pink light swatch of a color picker's default palette.</summary>
    ColorSwatchPinkLight,

    /// <summary>The name of the rose light swatch of a color picker's default palette.</summary>
    ColorSwatchRoseLight,

    /// <summary>The name of the stone swatch of a color picker's default palette.</summary>
    ColorSwatchStone,

    /// <summary>The name of the slate swatch of a color picker's default palette.</summary>
    ColorSwatchSlate,

    /// <summary>The name of the black swatch of a color picker's default palette.</summary>
    ColorSwatchBlack,

    /// <summary>The name of the white swatch of a color picker's default palette.</summary>
    ColorSwatchWhite,

    /// <summary>The button that writes the range a range date picker holds: on a phone, and where it confirms.</summary>
    DatePickerConfirmRange,

    /// <summary>The option a phone's list of preset ranges shows while it names none.</summary>
    DatePickerPresetsPlaceholder,

    /// <summary>What a screen reader calls a carousel: its <c>aria-roledescription</c>.</summary>
    CarouselRole,

    /// <summary>The accessible name of a carousel.</summary>
    CarouselLabel,

    /// <summary>What a screen reader calls one slide of a carousel: its <c>aria-roledescription</c>.</summary>
    CarouselSlideRole,

    /// <summary>The accessible name of a slide: its place, and how many slides there are.</summary>
    CarouselSlideLabel,

    /// <summary>The accessible name of a carousel's previous button.</summary>
    CarouselPrevious,

    /// <summary>The accessible name of a carousel's next button.</summary>
    CarouselNext,

    /// <summary>The accessible name of a carousel's row of indicators.</summary>
    CarouselIndicators,

    /// <summary>The accessible name of one indicator of a carousel: the slide it shows.</summary>
    CarouselShowSlide,

    /// <summary>The accessible name of a phone field's country button, before the country it shows.</summary>
    PhoneChangeCountry,

    /// <summary>The reconnect overlay's message while the page tries to reach its app again.</summary>
    ConnectionReconnecting,

    /// <summary>The reconnect overlay's message while the browser reports itself offline.</summary>
    ConnectionOffline,

    /// <summary>The reconnect overlay's message once the first attempts have failed.</summary>
    ConnectionStillTrying,

    /// <summary>The reconnect overlay's button that tries to reconnect at once.</summary>
    ConnectionRetry,

    /// <summary>The reconnect overlay's button that reloads the page.</summary>
    ConnectionReload,

    /// <summary>The reconnect overlay's message while the app is being updated.</summary>
    ConnectionUpdating,

    /// <summary>The reconnect overlay's message while a sign-in or sign-out reconnects the page.</summary>
    ConnectionAuthenticating,

    /// <summary>The reconnect overlay's message once the page's session is gone.</summary>
    ConnectionSessionTimedOut,

    /// <summary>The accessible name of a command palette's button that empties its search box.</summary>
    CommandClear,

    /// <summary>The accessible name of a command palette's button that closes the modal it is in.</summary>
    CommandClose,

    /// <summary>
    ///     What the person is told, in a toast, when they acted on something their account may not do: the
    ///     handler's <c>[Authorize]</c> turned them away and nothing was changed.
    /// </summary>
    HandlerForbidden,

    /// <summary>
    ///     What a page says, inside the app's layout, to a signed-in person whose account may not open it.
    /// </summary>
    PageForbidden,

    /// <summary>The title of the dialog an action's <c>Confirm("…")</c> asks in, above the question.</summary>
    ConfirmHeading,

    /// <summary>The button of the confirm dialog that lets the action go.</summary>
    ConfirmYes,

    /// <summary>The button of the confirm dialog that calls the action off.</summary>
    ConfirmNo,

    /// <summary>
    ///     A printed PDF's page number, at the foot of every page: <c>{0}</c> is the page, <c>{1}</c> how many
    ///     there are.
    /// </summary>
    PdfPageNumber,

    /// <summary>What a table drawn from a query (<c>Ui.Table.Of(query)</c>) says in its one row when the query found nothing.</summary>
    TableEmpty,

    /// <summary>The button that opens a filter set's panel, and the panel's heading.</summary>
    Filters,

    /// <summary>The filter panel's button that takes every filter off.</summary>
    FiltersClear,

    /// <summary>The button beside a filter set's badges that takes every filter off.</summary>
    FiltersClearAll,

    /// <summary>The filter panel's button that closes it.</summary>
    FiltersClose,

    /// <summary>The accessible name of a filter badge's remove button. <c>{0}</c> is the filter's label.</summary>
    FilterRemove,

    /// <summary>What a datetime picker says while no date and time is chosen.</summary>
    DatetimePickerPlaceholder,

    /// <summary>What a range datetime picker says while no range is chosen.</summary>
    DatetimePickerRangePlaceholder,

    /// <summary>The accessible name of the button that empties a datetime picker.</summary>
    DatetimePickerClear,

    /// <summary>The heading over a datetime picker's times, and the label beside its time field.</summary>
    DatetimePickerTime,

    /// <summary>The label beside a range datetime picker's start time.</summary>
    DatetimePickerStart,

    /// <summary>The label beside a range datetime picker's end time.</summary>
    DatetimePickerEnd,

    /// <summary>What a range datetime picker says while its end is not after its start.</summary>
    DatetimePickerEndBeforeStart,

    /// <summary>The button that confirms a datetime picker's waiting choice.</summary>
    DatetimePickerSelect,

    /// <summary>What a form's list says when something chosen in it — an id, a row's key — is not in the database.</summary>
    ValidationNotFound,

    /// <summary>What a form's list of rows says when two of its rows have the same key.</summary>
    ValidationDuplicateRow,

    /// <summary>What a date picker says of a date typed before its earliest, written into its <c>{0}</c>.</summary>
    ValidationDateMin,

    /// <summary>What a date picker says of a date typed after its latest, written into its <c>{0}</c>.</summary>
    ValidationDateMax,

    /// <summary>What a date or time picker says of a date or time typed that cannot be picked, written into its <c>{0}</c>.</summary>
    ValidationUnavailable,

    /// <summary>What a range picker says of a range shorter than its fewest days, written into its <c>{0}</c>.</summary>
    ValidationRangeMin,

    /// <summary>What a range picker says of a range longer than its most days, written into its <c>{0}</c>.</summary>
    ValidationRangeMax,

    /// <summary>What a time or datetime picker says of a time typed before its earliest, written into its <c>{0}</c>.</summary>
    ValidationTimeMin,

    /// <summary>What a time or datetime picker says of a time typed after its latest, written into its <c>{0}</c>.</summary>
    ValidationTimeMax,

    /// <summary>
    ///     What a text longer than it may be says: <c>Rules.TooLong(max)</c>, and a <c>[StringLength]</c> or
    ///     <c>[MaxLength]</c> on a text with no message of its own. <c>{0}</c> is the most characters it may hold.
    /// </summary>
    ValidationTooLong,

    /// <summary>What a text shorter than a <c>[MinLength]</c> says. <c>{0}</c> is the fewest characters it must hold.</summary>
    ValidationTooShort,

    /// <summary>
    ///     What a text outside a <c>[StringLength]</c> with a minimum, or a <c>[Length]</c>, says. <c>{0}</c> and
    ///     <c>{1}</c> are the fewest and the most characters.
    /// </summary>
    ValidationLength,

    /// <summary>What a list with more items than a <c>[MaxLength]</c> says. <c>{0}</c> is the most it may hold.</summary>
    ValidationTooMany,

    /// <summary>What a list with fewer items than a <c>[MinLength]</c> says. <c>{0}</c> is the fewest it must hold.</summary>
    ValidationTooFew,

    /// <summary>What a list outside a <c>[Length]</c> says. <c>{0}</c> and <c>{1}</c> are the fewest and the most items.</summary>
    ValidationCount,

    /// <summary>What a value outside a <c>[Range]</c> says. <c>{0}</c> and <c>{1}</c> are its least and its greatest.</summary>
    ValidationBetween,

    /// <summary>What an <c>[EmailAddress]</c> says of text that is no email address.</summary>
    ValidationEmail,

    /// <summary>What a <c>[Phone]</c> says of text that is no phone number.</summary>
    ValidationPhone,

    /// <summary>What a <c>[Url]</c> says of text that is no http, https or ftp address.</summary>
    ValidationUrl,

    /// <summary>What a <c>[CreditCard]</c> says of text that is no card number.</summary>
    ValidationCreditCard,

    /// <summary>What a <c>[RegularExpression]</c> says of text it does not match.</summary>
    ValidationPattern,

    /// <summary>What a <c>[Compare]</c> says of a value that differs from the other field's. <c>{0}</c> is that field's name.</summary>
    ValidationMatch,

    /// <summary>What a <c>[FileExtensions]</c> says of a file of another kind. <c>{0}</c> lists the extensions it accepts.</summary>
    ValidationFileType,

    /// <summary>What an <c>[AllowedValues]</c> or a <c>[DeniedValues]</c> says of a value it does not let through.</summary>
    ValidationNotAllowed,

    /// <summary>What a <c>[Base64String]</c> says of text that is no Base64.</summary>
    ValidationBase64,

    /// <summary>What an <c>[EnumDataType]</c> says of a value its enum does not name.</summary>
    ValidationInvalid,

    /// <summary>The question a form's <c>.ConfirmLeave()</c> asks when it is given none of its own.</summary>
    ConfirmLeaveQuestion,

    /// <summary>A form's button back to its list, in <c>Ui.FormButtons</c>.</summary>
    FormButtonsCancel,

    /// <summary>A form's button that saves it, in <c>Ui.FormButtons</c>.</summary>
    FormButtonsSave,

    /// <summary>A form's button that deletes its record, in <c>Ui.FormButtons</c>, and the title of the question it asks first.</summary>
    FormButtonsRemove,

    /// <summary>A list row's menu item, in <c>Ui.RowActions</c>, that opens the row to be edited.</summary>
    RowActionsEdit,

    /// <summary>A list row's menu item, in <c>Ui.RowActions</c>, that deletes it, and the title of the question it asks first.</summary>
    RowActionsRemove,

    /// <summary>What the heading of a list's row actions column says to a screen reader, where the page gives it no words.</summary>
    RowActionsHeading,

    /// <summary>What a delete in <c>Ui.FormButtons</c> or <c>Ui.RowActions</c> asks when it is given no question of its own.</summary>
    RemoveQuestion,

    // 232 and 233 were SignOut and SignOutQuestion, a menu item's retired .SignOut() step (RASK364): never reused.

    /// <summary>
    ///     What a page says, inside the app's layout, at an address no page answers: the built-in not-found page's
    ///     sentence, and <c>Ui.NotFound</c>'s.
    /// </summary>
    PageNotFound = 234,

    /// <summary>A list row's menu item, in <c>Ui.RowActions</c>, that opens it to be looked at.</summary>
    RowActionsView,

    /// <summary>What a select or a pillbox given its rows by <c>.Choices(…)</c> shows while nothing is chosen.</summary>
    SelectChoose,

    /// <summary>What a tab of <c>Ui.FormTabs</c> says to a screen reader beside its red count: how many of its fields to correct.</summary>
    FormTabsInvalid,

    /// <summary>What a <c>Ui.Chart</c> of lines is called to a screen reader: the start of its drawing's name.</summary>
    ChartLine,

    /// <summary>What a <c>Ui.Chart</c> of areas is called to a screen reader.</summary>
    ChartArea,

    /// <summary>What a <c>Ui.Chart</c> of bars is called to a screen reader.</summary>
    ChartBar,

    /// <summary>What a <c>Ui.Chart</c> of points alone is called to a screen reader.</summary>
    ChartScatter,

    /// <summary>What a <c>Ui.Chart</c> pie is called to a screen reader.</summary>
    ChartPie,

    /// <summary>What a <c>Ui.Chart</c> pie with a hole is called to a screen reader.</summary>
    ChartDonut,

    /// <summary>What a <c>Ui.Chart</c> mixing kinds, or drawing none, is called to a screen reader.</summary>
    Chart,

    /// <summary>What a <c>Ui.Chart</c>'s name says to a screen reader of a chart with no rows.</summary>
    ChartNoData,

    /// <summary>How many rows a <c>Ui.Chart</c> has, and its first and last row's names, to a screen reader.</summary>
    ChartDataPoints,

    /// <summary>What a <c>Ui.Chart</c> of one row says of it to a screen reader.</summary>
    ChartDataPoint,

    /// <summary>How many slices a <c>Ui.Chart</c> pie has, and its first and last, to a screen reader.</summary>
    ChartSlices,

    /// <summary>What a <c>Ui.Chart</c> pie of one slice says of it to a screen reader.</summary>
    ChartSlice,

    /// <summary>The least and the most value of a <c>Ui.Chart</c>, to a screen reader.</summary>
    ChartValueRange,

    /// <summary>The heading of a <c>Ui.Chart</c>'s one series nothing names, in the table of its rows a screen reader reads.</summary>
    ChartColumnValue,

    /// <summary>The heading of a <c>Ui.Chart</c>'s series nothing names, beside others, in the table of its rows.</summary>
    ChartColumnSeries,

    /// <summary>The heading of a <c>Ui.Chart</c>'s row numbers, in the table of its rows, where nothing names a row.</summary>
    ChartColumnRow,

    /// <summary>The heading of a <c>Ui.Chart</c>'s rows named by a date, in the table of its rows.</summary>
    ChartColumnDate,

    /// <summary>The heading of a <c>Ui.Chart</c>'s rows named by a label, in the table of its rows.</summary>
    ChartColumnLabel,

    /// <summary>
    ///     What a filter badge says after its label when the filter holds two or more names
    ///     (<c>Ui.Filter.Shown(names)</c>). <c>{0}</c> is how many.
    /// </summary>
    FiltersSelectedCount,

    /// <summary>
    ///     A title for the layout's unsaved-changes dialog in the catalog's words, for a layout that titles it:
    ///     <c>Ui.ConfirmLeave.Heading(RaskStrings.Get(RaskString.ConfirmLeaveHeading, "Unsaved changes"))</c>.
    /// </summary>
    ConfirmLeaveHeading,

    /// <summary>What a range filter's first field says while it is empty (<c>Ui.Filter.Range</c>), and is called to a screen reader.</summary>
    FilterRangeFrom,

    /// <summary>What a range filter's second field says while it is empty (<c>Ui.Filter.Range</c>), and is called to a screen reader.</summary>
    FilterRangeTo,

    /// <summary>What a range filter's badge says after its label when only its least is set: <c>{0}</c> is the least.</summary>
    FilterRangeAtLeast,

    /// <summary>What a range filter's badge says after its label when only its most is set: <c>{0}</c> is the most.</summary>
    FilterRangeAtMost,

    /// <summary>What a range filter's badge says after its label when both ends are set: <c>{0}</c> the least, <c>{1}</c> the most.</summary>
    FilterRangeBetween,

    /// <summary>The accessible name of a toast's close control (<c>Ui.Toast</c>), which shows only a cross.</summary>
    ToastClose,

    /// <summary>What a number below a value object's least says (<c>Number(Min: …)</c>, <c>Integer(Min: …)</c>). <c>{0}</c> is the least.</summary>
    ValidationNumberMin,

    /// <summary>What a number above a value object's greatest says (<c>Number(Max: …)</c>, <c>Integer(Max: …)</c>). <c>{0}</c> is the greatest.</summary>
    ValidationNumberMax,

    /// <summary>What a number with more decimal places than a value object's <c>Number(Scale: …)</c> says. <c>{0}</c> is the most.</summary>
    ValidationDecimals,

    /// <summary>What a range's end before its start says (<c>Range(Start, End)</c>). <c>{0}</c> is the start.</summary>
    ValidationRangeNotBefore,

    /// <summary>What a strict range's end not after its start says (<c>Range(Start, End, Strict: true)</c>). <c>{0}</c> is the start.</summary>
    ValidationRangeAfter,

    /// <summary>The badge beside the label of a field that must be filled (<c>Ui.Field</c>, a control's <c>Label</c>).</summary>
    FieldRequired,

    /// <summary>What a save over an aggregate somebody else saved since it was read says, about the whole form (<c>Find(id, version)</c>, <c>Update</c>, <c>Save()</c>).</summary>
    ValidationChangedSince,

    /// <summary>
    ///     What a value outside a <c>[Range]</c> whose least is exclusive (<c>MinimumIsExclusive = true</c>) says. <c>{0}</c>
    ///     is the least, which it must be greater than, and <c>{1}</c> the greatest it may be.
    /// </summary>
    ValidationAboveAndAtMost,

    /// <summary>
    ///     What a value outside a <c>[Range]</c> whose greatest is exclusive (<c>MaximumIsExclusive = true</c>) says.
    ///     <c>{0}</c> is the least it may be, and <c>{1}</c> the greatest, which it must be less than.
    /// </summary>
    ValidationAtLeastAndBelow,

    /// <summary>
    ///     What a value outside a <c>[Range]</c> exclusive at both ends says. <c>{0}</c> is the least, which it must be
    ///     greater than, and <c>{1}</c> the greatest, which it must be less than.
    /// </summary>
    ValidationAboveAndBelow,

    /// <summary>What a table cell bound to a <c>bool</c> that is true says (<c>Ui.TableCell.For</c>).</summary>
    TableCellYes,

    /// <summary>What a table cell bound to a <c>bool</c> that is false says (<c>Ui.TableCell.For</c>).</summary>
    TableCellNo,

    /// <summary>What a value object declared from <c>Url</c> says of text that is no absolute http or https address.</summary>
    ValidationWebAddress,

    /// <summary>What a value not greater than a FluentValidation <c>GreaterThan</c> says. <c>{0}</c> is the value it must be greater than.</summary>
    ValidationAbove,

    /// <summary>What a value not less than a FluentValidation <c>LessThan</c> says. <c>{0}</c> is the value it must be less than.</summary>
    ValidationBelow,

    /// <summary>What a text not exactly as long as a FluentValidation <c>Length(n)</c> says. <c>{0}</c> is the length.</summary>
    ValidationExactLength,

    /// <summary>
    ///     What a number with more digits than a FluentValidation <c>PrecisionScale</c> allows says. <c>{0}</c> is the most
    ///     digits in total, and <c>{1}</c> the most of them after the decimal point.
    /// </summary>
    ValidationDigits,

    /// <summary>
    ///     The heading of an aggregate's editor over a record not yet saved (<c>Driver.Editor(…)</c>): "New driver". <c>{0}</c>
    ///     is the aggregate's name, lowered; the heading starts with a capital.
    /// </summary>
    EditorNew,

    /// <summary>
    ///     The heading of an aggregate's editor over a stored record (<c>Driver.Editor(…)</c>): "Edit driver". <c>{0}</c> is
    ///     the aggregate's name, lowered; the heading starts with a capital.
    /// </summary>
    EditorEdit,

    /// <summary>What an aggregate's editor shows for a record deleted since it was opened (<c>Driver.Editor(…)</c>).</summary>
    EditorNotFound,

    /// <summary>The label of an aggregate's editor's delete button (<c>Driver.Editor(…)</c>).</summary>
    EditorDelete,

    /// <summary>What an aggregate's editor asks before it deletes its record (<c>Driver.Editor(…)</c>).</summary>
    EditorDeleteQuestion,

    /// <summary>The Clear beside a field whose value may be taken away rather than kept (<c>Change&lt;T&gt;</c>, <c>Ui.Field.Bind</c>).</summary>
    ChangeClear,

    /// <summary>What a bound file field says of a file larger than it takes (<c>Ui.Field.Bind</c> over an <c>Upload</c>).</summary>
    FileTooLarge,

    /// <summary>
    ///     What a select or a pillbox given <c>.NoneMeansAll()</c> shows while nothing is chosen: a filter that holds
    ///     nothing is in force for every row.
    /// </summary>
    SelectAll,

    /// <summary>What an empty file says (<c>FileValue</c>).</summary>
    ValidationFileEmpty,

    /// <summary>What a file larger than a value object's <c>FileValue(MaxSize: …)</c> says. <c>{0}</c> is the most it may be (<c>10 MB</c>).</summary>
    ValidationFileTooLarge,

    /// <summary>What a file whose bytes are not of the type its name says says (<c>FileValue</c>). <c>{0}</c> is that type (<c>.pdf</c>).</summary>
    ValidationFileContent,

    /// <summary>
    ///     What a write over a row somebody else deleted since it was read says, about the whole form (an operation's entry
    ///     at a version, the editor dialog's delete).
    /// </summary>
    ValidationDeletedSince,

    /// <summary>
    ///     What a unique index says when there is no sentence to name the row the
    ///     value collided with — another tenant's, or one that cannot be read (Rask.Data).
    /// </summary>
    ValidationTaken,

    /// <summary>
    ///     What a delete refused by a table the model does not map says: there are no names to say (Rask.Data). It ends with
    ///     what to do next, as <see cref="ValidationInUseBy" /> does.
    /// </summary>
    ValidationInUse,

    /// <summary>
    ///     What a reference says when the row it names is not there — "No such vehicle." — its <c>{0}</c> the referenced
    ///     aggregate's name (Rask.Data).
    /// </summary>
    ValidationNoSuch,

    /// <summary>
    ///     What a <c>NotFound</c> says of a key no row has — <c>Find(id)</c> — "No such vehicle: 42.", its
    ///     <c>{0}</c> the aggregate's name and <c>{1}</c> the key (Rask.Data).
    /// </summary>
    NoSuchKey,

    /// <summary>What a currency code ISO 4217 does not have says (<c>Currency.Of</c>). <c>{0}</c> is the code as given.</summary>
    MoneyCurrencyUnknown,

    /// <summary>What a country code ISO 3166-1 does not have says (<c>Country.Of</c>). <c>{0}</c> is the code as given.</summary>
    MoneyCountryUnknown,

    /// <summary>
    ///     What a net and a gross the VAT rate does not join says (<c>Pricing.FromBoth</c>). <c>{0}</c> is the net, <c>{1}</c>
    ///     the gross, <c>{2}</c> the rate in percent.
    /// </summary>
    MoneyPricingRate,

    /// <summary>
    ///     What a net above the gross, or of the other sign, says (<c>Pricing.FromBoth</c>). <c>{0}</c> is the net,
    ///     <c>{1}</c> the gross.
    /// </summary>
    MoneyPricingNet,

    /// <summary>What two amounts of two currencies counted together say (<c>Money</c>). <c>{0}</c> and <c>{1}</c> are the codes.</summary>
    MoneyCurrencyMismatch,

    /// <summary>
    ///     What a sign-in name another account holds says, under the <c>Name</c> field (<c>User.Create</c>,
    ///     <c>User.Update</c> of an app's <c>IUser</c>; Rask.Auth).
    /// </summary>
    AccountNameTaken,

    /// <summary>
    ///     What an email address another account holds says, under the <c>Name</c> field (<c>User.Create</c>,
    ///     <c>User.Update</c> of an app's <c>IUser</c>; Rask.Auth).
    /// </summary>
    AccountEmailTaken,

    /// <summary>What a sign-in that is no email address says, under the <c>Name</c> field (Rask.Auth).</summary>
    AccountEmailInvalid,

    /// <summary>What a blank or too long sign-in name says (Rask.Auth). <c>{0}</c> is the longest it may be.</summary>
    AccountNameLength,

    /// <summary>What a too short password says (Rask.Auth). <c>{0}</c> is the fewest characters it may have.</summary>
    AccountPasswordTooShort,

    /// <summary>What a password too long for bcrypt says (Rask.Auth). <c>{0}</c> is the most bytes it may have.</summary>
    AccountPasswordTooLong,

    /// <summary>
    ///     What a form over a record says when the record was saved by someone else while the reader was changing it
    ///     (<c>Ui.Form.Model(query)</c>): "Someone changed this meanwhile." Their own input is kept.
    /// </summary>
    FormChangedMeanwhile,

    /// <summary>The button beside <see cref="FormChangedMeanwhile" /> that drops the reader's input for the record as stored now.</summary>
    FormReload,

    /// <summary>What a write to an archived record says (one whose <c>ArchivedAt</c> is set): "Archived — read only."</summary>
    ArchivedReadOnly = 310,

    /// <summary>What signing in to an archived tenant's account says (Rask.Auth): "The account is archived."</summary>
    TenantArchived = 311,

    /// <summary>The banner over every page of an archived tenant an administrator entered: "Archived account — read only".</summary>
    TenantArchivedBanner = 312,

    /// <summary>A list row's archive item (<c>Ui.RowActions</c>): "Archive".</summary>
    RowActionsArchive = 313,

    /// <summary>A list row's restore item (<c>Ui.RowActions</c>): "Restore".</summary>
    RowActionsRestore = 314,

    /// <summary>What the archive item asks first: "Archive it? It is kept, read only, and can be restored."</summary>
    ArchiveQuestion = 315,

    /// <summary>What the restore item asks first: "Restore it?"</summary>
    RestoreQuestion = 316,

    /// <summary>A list's filter that shows the archived rows (<c>Ui.Filter.Archived</c>): "Archived".</summary>
    FilterArchived = 317,

    /// <summary>What a value object declared from <c>TaxNumber</c> says of text that is no tax number. <c>{0}</c> is an example of one.</summary>
    ValidationTaxNumber = 325,

    /// <summary>What a value object declared from <c>Iban</c> says of text that is no IBAN. <c>{0}</c> is an example of one.</summary>
    ValidationIban = 326,

    /// <summary>
    ///     What a unique index on a <c>Name</c> says with no sentence of its own: "A tank with this name already exists.",
    ///     its <c>{0}</c> the type's name (Rask.Data).
    /// </summary>
    ValidationNameTaken = 318,

    /// <summary>
    ///     What a unique index on any other member says with no sentence of its own: "A supplier with this tax number
    ///     already exists.", its <c>{0}</c> the member's name and <c>{1}</c> the type's (Rask.Data).
    /// </summary>
    ValidationValueTaken = 319,

    /// <summary>
    ///     What a unique index on a reference says with no sentence of its own: "The pistol already belongs to another
    ///     tank.", its <c>{0}</c> the referenced row's name and <c>{1}</c> the aggregate holding the reference (Rask.Data).
    /// </summary>
    ValidationTakenByAnother = 320,

    /// <summary>
    ///     What a delete the database refuses says when nothing worded it: "The driver cannot be deleted: a delivery note
    ///     refers to it. Delete or change that delivery note first." — what to do next included — its <c>{0}</c> the
    ///     deleted type's name and <c>{1}</c> the referencing one's (Rask.Data).
    /// </summary>
    ValidationInUseBy = 321,

    /// <summary>What an aggregate's editor says once it saved its record: "Tank saved.", its <c>{0}</c> the aggregate's name.</summary>
    EditorSaved = 322,

    /// <summary>What an aggregate's editor says once it deleted its record: "Tank deleted.", its <c>{0}</c> the aggregate's name.</summary>
    EditorDeleted = 323,

    /// <summary>The heading of the question an aggregate's editor asks before a delete: "Delete tank", its <c>{0}</c> the aggregate's name.</summary>
    EditorDeleteHeading = 324,

    /// <summary>
    ///     What a phone number says that carries its national prefix after its calling code (<c>+36 06 30…</c>).
    ///     <c>{0}</c> is the calling code, <c>{1}</c> the national prefix, <c>{2}</c> the number as it is meant.
    ///     Its value is pinned: 310 to 326 are claimed by keys other branches add alongside it.
    /// </summary>
    PhoneNationalPrefixAfterCountryCode = 327,

    /// <summary>
    ///     What a value a code does not declare says (<c>FuelType.Create(9)</c> of a <c>Rask.Values.Code</c>, or a save
    ///     writing one a column held). <c>{0}</c> is the value as stored.
    /// </summary>
    ValidationCodeUnknown = 331,

    /// <summary>
    ///     What a save writing a <c>[Retired]</c> value of a code to a row that did not hold it says. <c>{0}</c> is the
    ///     value's name.
    /// </summary>
    ValidationCodeRetired = 332,

    /// <summary>
    ///     What a field says once its × was clicked: the stored value is taken away when the form is saved
    ///     (an operation's nullable <c>Secret</c> or <c>Attachment</c>, <c>Ui.Input.Bind</c>).
    /// </summary>
    ClearedOnSave = 333,

    /// <summary>The link beside <see cref="ClearedOnSave" /> that keeps the stored value after all.</summary>
    ClearUndo = 334,

    /// <summary>
    ///     What an exclusive range — a range saying <c>Exclusive</c> — says when a save overlaps another row's:
    ///     "This period overlaps another one." (Rask.Data).
    /// </summary>
    ValidationOverlaps = 328,

    /// <summary>
    ///     What an exclusive range says when a save overlaps a row the save can name: "This period overlaps Ada,
    ///     3/1/2026 – 3/10/2026.", its <c>{0}</c> the other row's title and <c>{1}</c> its period (Rask.Data).
    /// </summary>
    ValidationOverlapsWith = 329,

    /// <summary>A range with no end, as <c>Format.Value</c> writes it: "3/1/2026 – open-ended", its <c>{0}</c> the start.</summary>
    RangeOpenEnded = 330,
}
