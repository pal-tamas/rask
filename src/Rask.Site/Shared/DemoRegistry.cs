namespace Rask.Site;

using static Rask.Site.Markup;

// The set of live demos a guide can embed inline. A guide's markdown references a demo with an
// HTML-comment marker — `<!-- demo:key -->` — and the Markdown component (segmented render) looks
// the key up here and mounts the built component in place of the marker. The marker is invisible
// when the same docs/*.md renders on GitHub, so the guides stay dual-purpose (repo docs + on-site).
//
// Each entry is a *deferred* factory (Func<Component>), not a prebuilt instance, for two reasons:
//   1. CodeSample and the demo components can only be constructed inside a LiveRenderContext — the
//      generated factory throws otherwise — so construction must happen during render, not at
//      static-init time.
//   2. Every embed must mint its own fresh, independently-stateful instance.
// The factory bodies name the demo components by their chain entries (CodeSample.Files(...),
// BindingTypedDemo, …), which the site's generated Markup class carries — imported above.
public static class DemoRegistry
{
    private static readonly IReadOnlyDictionary<string, Func<Component>> Map =
        new Dictionary<string, Func<Component>>(StringComparer.Ordinal)
        {
            // --- Routing guide (code-only samples; the running showcase *is* the live demo) ---
            ["routing-nested-layout"] = () => Markup.CodeSample
                .Files(["RoutingLayoutDemo.cs", "RoutingNestedProfile.cs"])
                .Notes("Component templates are joined to the parent's. An empty child template (\"\") means "
                + "\"default child for this layout\". This very showcase is built that way — every page "
                + "declares [ParentRoute(typeof(ShowcaseLayout))]."),
            ["routing-route-state"] = () => Markup.CodeSample
                .Files(["PathDisplay.cs"])
                .Notes("Subscribe to RouteState.Changed in OnMount and unsubscribe in OnUnmount. Useful for "
                + "components rendered above the Router (sidebars, breadcrumbs, the header path display) "
                + "that must refresh on every nav, including browser back/forward."),
            // Live: change the current URL's query with Go. GoDemo.cs is the teaching source.
            ["routing-navigator"] = () => Markup.CodeSample.Files(["GoDemo.cs"]).Result(GoQueryDemo),

            // --- Forms guide: two-way binding ---
            ["binding-manual"] = () => Markup.CodeSample
                .Files(["BindingManualDemo.cs"])
                .Notes("The low-level path: wire Value and the event handler yourself. Works for any input "
                + "type, but you parse and re-render manually.")
                .Result(BindingManualDemo),
            ["binding-typed"] = () => Markup.CodeSample
                .Files(["BindingTypedDemo.cs"])
                .Notes("Bind reads the expression — the property name becomes the input name and the property "
                + "type picks the input type. A bound field waits for the next action. Live writes it as "
                + "you type, so the greeting follows. One call replaces Value + OnInput + parsing.")
                .Result(BindingTypedDemo),
            ["binding-multi"] = () => Markup.CodeSample
                .Files(["BindingMultiDemo.cs"])
                .Notes("Bind is the same step on every control: a checkbox for a bool, an input for a number, "
                + "the kit's date picker for a date and its listbox for a choice. Each says Live, so the "
                + "readout follows it.")
                .Result(BindingMultiDemo),
            ["binding-textarea"] = () => Markup.CodeSample
                .Files(["BindingTextareaDemo.cs"])
                .Notes("A Textarea binds as an input does. Live writes the model as you type, after a short "
                + "pause, so the echo updates without blur or submit.")
                .Result(BindingTextareaDemo),

            // --- Forms guide: validation ---
            ["validation-inline"] = () => Markup.CodeSample
                .Files(["InlineValidateDemo.cs", "LoginModel.cs"])
                .Notes("Inline Validate: on a field or the whole form — no extra package. Return the error "
                + "strings for the value; an empty result means valid.")
                .Result(InlineValidateDemo),
            ["validation-value-object"] = () => Markup.CodeSample
                .Files(["ValueObjectValidateDemo.cs", "DestinationName.cs", "DestinationModel.cs"])
                .Notes("The rules live in a value object and the field's Validate names them — required, length "
                + "and format in one place, shared with the domain.")
                .Result(ValueObjectValidateDemo),
            ["validation-date-range"] = () => Markup.CodeSample
                .Files(["DateRangeDemo.cs", "HolidayDates.cs"])
                .Notes("One DateRange property, two date pickers under one label. A last day before the first and the "
                + "holiday's own two-week rule are both said under the second picker; what is booked reads its days, "
                + "whether it lies in this month and this quarter, and whether it takes in today.")
                .Result(DateRangeDemo),
            ["validation-bind-timing"] = () => Markup.CodeSample
                .Files(["BindTimingDemo.cs", "DestinationName.cs", "ItineraryModel.cs"])
                .Notes("A bound field waits for the next action. Live sends it as you type, Blur when you leave "
                + "it. A list, a switch or a date follows the same rule: the list shows the pick at once and "
                + "writes it with Save, the Live switch writes as it is flipped. Watch what the model holds while "
                + "you fill in each one, then press Save. Travellers is a whole number: 1.5 is not saved and not "
                + "called empty, the field says what it could not read.")
                .Result(BindTimingDemo),
            ["validation-fields"] = () => Markup.CodeSample
                .Files(["ValidationFieldsDemo.cs"])
                .Notes("Also supported: DataAnnotations attributes on the model, with a Validation.Message under "
                + "each input — the message appears on submit and clears at the first keystroke of the correction.")
                .Result(ValidationFieldsDemo),
            ["validation-fluent"] = () => Markup.CodeSample
                .Files(["FluentValidationDemo.cs", "OrderModel.cs", "OrderValidator.cs"])
                .Notes("An AbstractValidator<TModel>, discovered at compile time and run by the form with nothing "
                + "declared — the RuleFor chains drive the same Validation.Message/Validation.Summary UI.")
                .Result(FluentValidationDemo),

            // --- Browser APIs guide: the typed wrappers over the platform, one live demo each (their
            //     standalone example pages folded into docs/browser-apis.md). ---
            ["web-apis"] = () => Markup.CodeSample.Files(["WebApiDemo.cs"]).Result(WebApiDemo),
            ["browser-intersection"] = () => Markup.CodeSample.Files(["IntersectionObserverDemo.cs"]).Result(IntersectionObserverDemo),
            ["browser-resize"] = () => Markup.CodeSample.Files(["ResizeObserverDemo.cs"]).Result(ResizeObserverDemo),
            ["browser-mutation"] = () => Markup.CodeSample.Files(["MutationObserverDemo.cs"]).Result(MutationObserverDemo),
            ["browser-geolocation"] = () => Markup.CodeSample.Files(["GeolocationDemo.cs"]).Result(GeolocationDemo),
            ["browser-geolocation-watch"] = () => Markup.CodeSample.Files(["GeolocationWatchDemo.cs"]).Result(GeolocationWatchDemo),
            ["browser-device-sensors"] = () => Markup.CodeSample.Files(["DeviceSensorsDemo.cs"]).Result(DeviceSensorsDemo),
            ["browser-gamepad"] = () => Markup.CodeSample.Files(["GamepadDemo.cs"]).Result(GamepadDemo),
            ["browser-vibration"] = () => Markup.CodeSample.Files(["VibrationDemo.cs"]).Result(VibrationDemo),
            ["browser-navigator-info"] = () => Markup.CodeSample.Files(["NavigatorInfoDemo.cs"]).Result(NavigatorInfoDemo),
            ["browser-network"] = () => Markup.CodeSample.Files(["NetworkInfoDemo.cs"]).Result(NetworkInfoDemo),
            ["browser-battery"] = () => Markup.CodeSample.Files(["BatteryDemo.cs"]).Result(BatteryDemo),
            ["browser-screen"] = () => Markup.CodeSample.Files(["ScreenInfoDemo.cs"]).Result(ScreenInfoDemo),
            ["browser-visual-viewport"] = () => Markup.CodeSample.Files(["VisualViewportDemo.cs"]).Result(VisualViewportDemo),
            ["browser-media-query"] = () => Markup.CodeSample.Files(["MediaQueryDemo.cs"]).Result(MediaQueryDemo),
            ["browser-page-visibility"] = () => Markup.CodeSample.Files(["PageVisibilityDemo.cs"]).Result(PageVisibilityDemo),
            ["browser-performance"] = () => Markup.CodeSample.Files(["PerformanceDemo.cs"]).Result(PerformanceDemo),
            ["browser-permissions"] = () => Markup.CodeSample.Files(["PermissionsDemo.cs"]).Result(PermissionsDemo),
            ["browser-storage"] = () => Markup.CodeSample.Files(["StorageDemo.cs"]).Result(StorageDemo),
            ["browser-indexeddb"] = () => Markup.CodeSample.Files(["IndexedDbDemo.cs"]).Result(IndexedDbDemo),
            ["browser-cookies"] = () => Markup.CodeSample.Files(["CookiesDemo.cs"]).Result(CookiesDemo),
            ["browser-storage-estimate"] = () => Markup.CodeSample.Files(["StorageEstimateDemo.cs"]).Result(StorageEstimateDemo),
            ["browser-clipboard"] = () => Markup.CodeSample.Files(["ClipboardDemo.cs"]).Result(ClipboardDemo),
            ["browser-speech"] = () => Markup.CodeSample.Files(["SpeechDemo.cs"]).Result(SpeechDemo),
            ["browser-speech-recognition"] = () => Markup.CodeSample.Files(["SpeechRecognitionDemo.cs"]).Result(SpeechRecognitionDemo),
            ["browser-media-session"] = () => Markup.CodeSample.Files(["MediaSessionDemo.cs"]).Result(MediaSessionDemo),
            ["browser-crypto"] = () => Markup.CodeSample.Files(["CryptoDemo.cs"]).Result(CryptoDemo),
            ["browser-file-system"] = () => Markup.CodeSample.Files(["FileSystemAccessDemo.cs"]).Result(FileSystemAccessDemo),
            ["browser-opfs"] = () => Markup.CodeSample.Files(["OriginPrivateFileSystemDemo.cs"]).Result(OriginPrivateFileSystemDemo),
            ["browser-webauthn"] = () => Markup.CodeSample.Files(["WebAuthnDemo.cs"]).Result(WebAuthnDemo),
            ["browser-broadcast-channel"] = () => Markup.CodeSample.Files(["BroadcastChannelDemo.cs"]).Result(BroadcastChannelDemo),
            ["browser-web-locks"] = () => Markup.CodeSample.Files(["WebLocksDemo.cs"]).Result(WebLocksDemo),
            ["browser-signaling"] = () => Markup.CodeSample.Files(["SignalingDemo.cs"]).Result(SignalingDemo),
            ["browser-webrtc"] = () => Markup.CodeSample.Files(["WebRtcDemo.cs"]).Result(WebRtcDemo),
            ["browser-notifications"] = () => Markup.CodeSample.Files(["NotificationsDemo.cs"]).Result(NotificationsDemo),
            ["browser-share"] = () => Markup.CodeSample
                .Files(["ShareDemo.cs"])
                .Notes("Shareable (Rask.Core) is headless — you render the trigger element, it hands you the "
                + "data-rask-share attribute to spread onto it. The shared client fires navigator.share inside "
                + "the click gesture, so the transient user activation survives even on the Server transport "
                + "(an imperative round-trip would lose it), and it works on every host. For a code-driven "
                + "share on the WASM host, await Navigator.Share(…) from Rask.Web.")
                .Result(ShareDemo),
            ["browser-gesture-bridge"] = () => Markup.CodeSample
                .Files(["GestureBridgeDemo.cs"])
                .Notes("The GestureTrigger family (Rask.Core) is headless like Shareable: each trigger hands your "
                + "element a data-rask-gesture attribute and the shared client runs the activation-gated API "
                + "inside the click gesture. That makes normally-WASM-only APIs reachable on every host, the "
                + "Server included — where an imperative RequestFullscreen() / EyeDropper.Open() / … call can't "
                + "run, because a round-trip would lose the transient user activation. Six typed triggers "
                + "ship: Trigger.Fullscreen, Trigger.ScreenOrientation, Trigger.EyeDropper, Trigger.Install, "
                + "Trigger.MediaCapture, and Trigger.PictureInPicture (the last two target a <video> via its "
                + "ElementRef). Capabilities that return a value (the eyedropper's hex, the install outcome) "
                + "post it back to the OnColor / OnResult / OnOutcome callback.")
                .Result(GestureBridgeDemo),

            // --- Forms guide: the remaining two-way-binding variants (their standalone /binding page
            //     folded into docs/forms.md). ---
            ["binding-nullable"] = () => Markup.CodeSample.Files(["BindingNullableDemo.cs"]).Result(BindingNullableDemo),
            ["binding-clear-default"] = () => Markup.CodeSample.Files(["BindingClearDefaultDemo.cs"]).Result(BindingClearDefaultDemo),
            ["binding-afterbind"] = () => Markup.CodeSample.Files(["BindingAfterBindDemo.cs"]).Result(BindingAfterBindDemo),
            ["binding-afterbind-async"] = () => Markup.CodeSample.Files(["BindingAfterBindAsyncDemo.cs"]).Result(BindingAfterBindAsyncDemo),

            // --- Forms guide: the form-controls matrix (each control controlled + bound). ---
            ["form-controls-input"] = () => Markup.CodeSample.Files(["FormControlsInputDemo.cs"]).Result(FormControlsInputDemo),
            ["form-controls-textarea"] = () => Markup.CodeSample.Files(["FormControlsTextareaDemo.cs"]).Result(FormControlsTextareaDemo),
            ["form-controls-select"] = () => Markup.CodeSample.Files(["FormControlsSelectDemo.cs"]).Result(FormControlsSelectDemo),
            ["form-submit-state"] = () => Markup.CodeSample.Files(["FormSubmitStateDemo.cs"]).Result(FormSubmitStateDemo),
            ["form-confirm-leave"] = () => Markup.CodeSample.Files(["FormConfirmLeaveDemo.cs"]).Result(FormConfirmLeaveDemo),
            ["form-confirm"] = () => Markup.CodeSample.Files(["FormConfirmDemo.cs"]).Result(FormConfirmDemo),
            ["floating-labels"] = () => Markup.CodeSample.Files(["FloatingLabelsDemo.cs", "AccountModel.cs"]).Result(FloatingLabelsDemo),

            // --- Forms guide: the remaining validation demos (their standalone /validation page folded in). ---
            ["validation-summary"] = () => Markup.CodeSample.Files(["ValidationSummaryDemo.cs"]).Result(ValidationSummaryDemo),
            ["validation-inline-async"] = () => Markup.CodeSample.Files(["InlineAsyncValidateDemo.cs", "PromoModel.cs"]).Result(InlineAsyncValidateDemo),
            ["validation-refused-save"] = () => Markup.CodeSample.Files(["RefusedSaveDemo.cs", "RouteNameTakenException.cs", "RouteModel.cs"]).Result(RefusedSaveDemo),
            ["validation-save-fails"] = () => Markup.CodeSample.Files(["SaveFailsDemo.cs", "RouteModel.cs"]).Result(SaveFailsDemo),
            ["validation-custom-attribute"] = () => Markup.CodeSample.Files(["CustomAttributeDemo.cs", "CustomAttributeModel.cs", "StrongPasswordAttribute.cs", "MatchesPropertyAttribute.cs", "NotBannedAttribute.cs"]).Result(CustomAttributeDemo),
            ["validation-async-attribute"] = () => Markup.CodeSample.Files(["AsyncAttributeDemo.cs", "NewsletterModel.cs", "UniqueEmailAttribute.cs"]).Result(AsyncAttributeDemo),
            ["validation-validatable-object"] = () => Markup.CodeSample.Files(["ValidatableObjectDemo.cs", "BookingModel.cs"]).Result(ValidatableObjectDemo),
            ["validation-fluent-async"] = () => Markup.CodeSample.Files(["FluentValidationAsyncDemo.cs", "TicketModel.cs", "TicketValidator.cs"]).Result(FluentValidationAsyncDemo),
            ["validation-fluent-in-type"] = () => Markup.CodeSample
                .Files(["FluentRulesInTypeDemo.cs", "SupplierModel.cs"])
                .Notes("The rules live in the model's own static Rules(InlineValidator<T>), found at compile time. "
                + "They tell each field what an attribute would: Name its maxlength and the required badge, E-mail "
                + "an email input, Rating its min and max.")
                .Result(FluentRulesInTypeDemo),
            ["validation-async"] = () => Markup.CodeSample.Files(["AsyncValidationDemo.cs", "SignupModel.cs", "UniqueUsernameValidator.cs"]).Result(AsyncValidationDemo),
            ["validation-programmatic"] = () => Markup.CodeSample.Files(["ProgrammaticValidateDemo.cs", "TaskModel.cs", "SlowTitleValidator.cs"]).Result(ProgrammaticValidateDemo),
            ["validation-first-error-wins"] = () => Markup.CodeSample.Files(["FirstErrorWinsDemo.cs", "LicenseModel.cs"]).Result(FirstErrorWinsDemo),
            ["validation-cross-field"] = () => Markup.CodeSample.Files(["CrossFieldSummaryDemo.cs", "TripModel.cs"]).Result(CrossFieldSummaryDemo),
            ["validation-nested-async"] = () => Markup.CodeSample.Files(["NestedAsyncWithLiveTotalsDemo.cs", "StorefrontModel.cs", "StorefrontAddress.cs", "StorefrontLineItem.cs"]).Result(NestedAsyncWithLiveTotalsDemo),

            // --- Forms guide: nested / complex models (their standalone /nested-forms page folded in). ---
            ["nested-subobject"] = () => Markup.CodeSample.Files(["NestedSubObjectDemo.cs", "CheckoutModel.cs", "AddressModel.cs"]).Result(NestedSubObjectDemo),
            ["nested-list-foreach"] = () => Markup.CodeSample.Files(["NestedListForeachDemo.cs", "CartModel.cs", "LineItem.cs"]).Result(NestedListForeachDemo),
            ["nested-list-indexer"] = () => Markup.CodeSample.Files(["NestedListIndexerDemo.cs", "InvoiceModel.cs", "SkuRow.cs"]).Result(NestedListIndexerDemo),
            ["nested-fluent"] = () => Markup.CodeSample.Files(["NestedFluentValidationDemo.cs", "NestedOrderModel.cs", "NestedOrderAddress.cs", "NestedOrderLine.cs", "NestedOrderValidator.cs", "NestedOrderAddressValidator.cs", "NestedOrderLineValidator.cs"]).Result(NestedFluentValidationDemo),

            // --- Forms guide: radio/checkbox groups + multi-select example components. ---

            // --- Composition guide: context, callbacks, virtualize, keyed lists, drag & drop, error
            //     boundaries (their standalone example pages folded into docs/composition.md). ---
            // The three ways to author a reusable unit — static method, stateless component, stateful
            // component — shown side by side; the three code tabs are the tiers themselves.
            ["component-tiers"] = () => Markup.CodeSample
                .Files(["TierStaticHelperDemo.cs", "TierStaticHelper.cs", "TierStatelessGreetingDemo.cs", "TierGreeting.cs", "TierStatefulCounterDemo.cs"])
                .Result(ComponentTiersDemo),
            ["context-theme"] = () => Markup.CodeSample.Files(["ContextThemeDemo.cs", "Theme.cs"]).Result(ContextThemeDemo),
            ["callback-rating"] = () => Markup.CodeSample.Files(["RatingStars.cs", "CallbackRatingDemo.cs"]).Result(CallbackRatingDemo),
            ["virtualize-items"] = () => Markup.CodeSample.Files(["VirtualizeItemsDemo.cs"]).Result(VirtualizeItemsDemo),
            ["virtualize-provider"] = () => Markup.CodeSample.Files(["VirtualizeProviderDemo.cs"]).Result(VirtualizeProviderDemo),
            ["virtualize-log"] = () => Markup.CodeSample.Files(["VirtualizeLogDemo.cs"]).Result(VirtualizeLogDemo),
            ["keyed-lists-reorder"] = () => Markup.CodeSample.Files(["KeyedListsReorderDemo.cs"]).Result(KeyedListsReorderDemo),
            ["master-detail"] = () => Markup.CodeSample.Files(["MasterDetailDemo.cs"]).Result(MasterDetailDemo),
            ["toast-built-in"] = () => Markup.CodeSample.Files(["BuiltInToastDemo.cs"]).Result(BuiltInToastDemo),
            ["drag-drop-sortable"] = () => Markup.CodeSample.Files(["DragDropSortableDemo.cs"]).Result(DragDropSortableDemo),
            ["drag-drop-kanban"] = () => Markup.CodeSample.Files(["DragDropKanbanDemo.cs"]).Result(DragDropKanbanDemo),
            ["boom-handler"] = () => Markup.CodeSample.Files(["BoomHandlerDemo.cs"]).Result(BoomHandlerDemo),
            ["boom-render"] = () => Markup.CodeSample.Files(["BoomRenderDemo.cs"]).Result(BoomRenderDemo),
            ["boom-nested"] = () => Markup.CodeSample.Files(["BoomNestedDemo.cs"]).Result(BoomNestedDemo),
            ["refused-handler"] = () => Markup.CodeSample.Files(["RefusedHandlerDemo.cs"]).Result(RefusedHandlerDemo),

            // --- Subscriptions guide: a publisher, two boards subscribed to every order, and a tracker watching one. ---
            ["subscription-orders"] = () => Markup.CodeSample
                .Files(["SubscriptionDemo.cs", "OrderBoard.cs", "OrderPlaced.cs", "OrderShipped.cs", "WatchOrder.cs", "WatchingOrders.cs"])
                .Notes("The boards know nothing about the buttons: each subscribes to OrderPlaced in Render, and a publish "
                + "through IDispatcher reaches them — as it would from a command handler or a background job. The tracker "
                + "above them watches ONE order, through a WatchOrder record its policy admits.")
                .Result(SubscriptionDemo),

            // --- Lifecycle guide: hooks, mount/unmount cycle, disposal, cancellation (their standalone
            //     example pages folded into docs/lifecycle.md). The demos embed the probe source — the
            //     teaching artifact — while Result mounts the live widget. ---
            //
            // Two demos that ran a CONTINUOUS loop have been removed: a live ticker whose poll loop was
            // awaited inside Mount, and a background metrics feed with its chart and gauge. The
            // ticker was the defect — a hook that never returns is a first render that never settles, so
            // this one page spent the whole prerender budget and then shipped to crawlers as a boot shell
            // (#1030) — and the rest went with it rather than leaving a page whose demos all tick. What
            // the guide teaches about ongoing work is now prose; nothing on this page runs a timer.
            ["lifecycle-hooks"] = () => Markup.CodeSample.Files(["LifecycleProbe.cs"]).Result(LifecycleProbe),
            ["lifecycle-cycle"] = () => Markup.CodeSample.Files(["LifecycleCycleProbe.cs"]).Result(LifecycleCycleDemo),
            ["disposal-sync"] = () => Markup.CodeSample.Files(["DisposableTimerProbe.cs"]).Result(DisposalSyncDemo),
            ["disposal-async"] = () => Markup.CodeSample.Files(["DisposableAsyncProbe.cs"]).Result(DisposalAsyncDemo),
            ["disposal-unmount"] = () => Markup.CodeSample.Files(["UnmountTimerProbe.cs"]).Result(DisposalUnmountDemo),
            ["cancellation"] = () => Markup.CodeSample.Files(["CancellationProbe.cs"]).Result(CancellationDemo),

            // --- JS-interop guide: element refs, scoped CSS, scoped JS / IJSRuntime, and the asset-
            //     loading story (their standalone example pages folded into docs/js-interop.md). ---
            ["js-interop-elementref"] = () => Markup.CodeSample
                .Files(["ElementRefDemo.cs", "ElementRefDemo.ts"])
                .Result(ElementRefDemo),
            ["js-interop-scoped-css"] = () => Markup.CodeSample
                .Files(["ScopedRed.cs", "ScopedBlue.cs", "ScopedRed.css", "ScopedBlue.css"])
                .Result(Div.Class("flex gap-2 flex-col")[ScopedRed, ScopedBlue]),
            ["js-interop-jsruntime"] = () => Markup.CodeSample.Files(["JsRuntimeDemo.cs"]).Result(JsRuntimeDemo),

            // --- CQRS guide: one vertical slice (query + result-command + event + a pipeline
            //     behaviour), dispatched reflection-free by the Rask.Cqrs source generator. ---
            ["cqrs-counter"] = () => Markup.CodeSample
                .Files(["CqrsCounterDemo.cs", "CqrsCounterStore.cs", "CounterState.cs", "GetCounterState.cs", "GetCounterStateHandler.cs", "IncrementCounter.cs", "IncrementCounterHandler.cs", "CounterIncremented.cs", "CounterIncrementedHandler.cs", "DispatchLogBehavior.cs"])
                .Notes("One slice: a query (GetCounterState), a command that returns "
                + "a value (IncrementCounter), an event the command publishes (CounterIncremented), "
                + "and a pipeline behaviour (DispatchLogBehavior) that wraps every dispatch — the "
                + "generator wires them with no runtime reflection.")
                .Result(CqrsCounterDemo),

            // --- Rask.Query guide: a Render query on ?page=, a dependent query, a function query and a
            //     per-row command, over the in-process parcel slice. ---
            ["query-parcels"] = () => Markup.CodeSample
                .Files(["QueryParcelsDemo.cs", "ParcelStore.cs", "Parcel.cs", "ParcelPage.cs", "GetParcelPage.cs", "GetParcelPageHandler.cs", "GetParcel.cs", "GetParcelHandler.cs", "ShipParcel.cs", "ShipParcelHandler.cs"])
                .Notes("Nothing here loads data by hand: each query follows its input, keeps its cache, and refetches "
                + "when a Ship command it is named by succeeds.")
                .Result(QueryParcelsDemo),

            // --- Data, full-text search and query guides: the full stack in the browser. A separate app
            //     (src/Rask.Site.DataDemo) framed lazily, so EF Core and SQLite stay out of this bundle. ---
            ["data-notes"] = () => DataNotesDemo,
            ["asset-basic-css"] = () => Markup.CodeSample
                .Files(["BasicScopedCss.cs", "BasicScopedCss.css"])
                .Result(BasicScopedCss),
            ["asset-js-only"] = () => Markup.CodeSample.Files(["JsOnlyDemo.cs", "JsOnlyDemo.ts"]).Result(JsOnlyDemo),
            ["js-interop-script-calls"] = () => Markup.CodeSample
                .Files(["ScriptCallsDemo.cs", "ScriptCallsDemo.ts"])
                .Result(ScriptCallsDemo),
            ["asset-twin-bundle"] = () => Markup.CodeSample
                .Files(["TwinA.cs", "TwinA.css"])
                .Result(Div.Class("flex gap-2 flex-wrap items-center")[TwinA, TwinB]),
            ["cached-report"] = () => Markup.CodeSample
                .Files(["CachedReportDemo.cs", "CachedReport.cs", "ReportDraws.cs"])
                .Notes("Hide and show the report: it is handed the kept markup, never mounted, so its caption still "
                + "says draw #1. Forget it, then hide and show: it is drawn afresh. In the browser the copy lives in "
                + "the tab; on a server, in the app's HybridCache or an in-process store, for every later request.")
                .Result(CachedReportDemo),
            ["asset-lazy-mount"] = () => Markup.CodeSample
                .Files(["LazyMount.cs", "LazyChild.cs", "LazyChild.css"])
                .Result(LazyMount),

            // --- Localization guide ---
            ["localization-formats"] = () => Markup.CodeSample.Files(["CultureFormatsDemo.cs"])
                .Title("The same values, four languages")
                .Notes("Fixed sample values and an explicit CultureInfo per call — a demo that read the "
                       + "ambient culture would reformat every other demo on this page.")
                .Result(CultureFormatsDemo),

            // --- Elements & the DSL guide: primitives, tag factories, universal props, SVG, and the
            //     HTML element catalog (their standalone example pages folded into docs/elements.md).
            //     Each demo already lived in its own *Demo.cs. ---
            ["primitives-text"] = () => Markup.CodeSample.Files(["PrimitivesTextDemo.cs"]).Result(PrimitivesTextDemo),
            ["primitives-raw"] = () => Markup.CodeSample.Files(["PrimitivesRawDemo.cs"]).Result(PrimitivesRawDemo),
            ["primitives-fragment"] = () => Markup.CodeSample.Files(["PrimitivesFragmentDemo.cs"]).Result(PrimitivesFragmentDemo),
            ["primitives-doctype"] = () => Markup.CodeSample.Files(["PrimitivesDoctypeDemo.cs"]).Result(PrimitivesDoctypeDemo),
            ["primitives-children"] = () => Markup.CodeSample.Files(["PrimitivesChildrenDemo.cs"]).Result(PrimitivesChildrenDemo),
            ["tags-text"] = () => Markup.CodeSample.Files(["TagsTextDemo.cs"]).Result(TagsTextDemo),
            ["tags-form"] = () => Markup.CodeSample.Files(["TagsFormDemo.cs"]).Result(TagsFormDemo),
            ["tags-table"] = () => Markup.CodeSample.Files(["TagsTableDemo.cs"]).Result(TagsTableDemo),
            ["tags-media"] = () => Markup.CodeSample.Files(["TagsMediaDemo.cs"]).Result(TagsMediaDemo),
            ["tags-void"] = () => Markup.CodeSample.Files(["TagsVoidDemo.cs"]).Result(TagsVoidDemo),
            ["props-id-class-style"] = () => Markup.CodeSample.Files(["PropsIdClassStyleDemo.cs"]).Result(PropsIdClassStyleDemo),
            ["props-data"] = () => Markup.CodeSample.Files(["PropsDataDemo.cs"]).Result(PropsDataDemo),
            ["props-aria"] = () => Markup.CodeSample.Files(["PropsAriaDemo.cs"]).Result(PropsAriaDemo),
            ["props-attributes"] = () => Markup.CodeSample.Files(["PropsAttributesDemo.cs"]).Result(PropsAttributesDemo),
            ["props-command"] = () => Markup.CodeSample.Files(["PropsCommandDemo.cs"]).Result(PropsCommandDemo),
            ["props-attribute-order"] = () => Markup.CodeSample.Files(["PropsAttributeOrderDemo.cs"]).Result(PropsAttributeOrderDemo),
            ["svg-shapes"] = () => Markup.CodeSample.Files(["SvgShapesDemo.cs"]).Result(SvgShapesDemo),
            ["svg-gradient"] = () => Markup.CodeSample.Files(["SvgGradientDemo.cs"]).Result(SvgGradientDemo),
            ["svg-clickable"] = () => Markup.CodeSample.Files(["SvgClickableDemo.cs"]).Result(SvgClickableDemo),
            ["svg-text"] = () => Markup.CodeSample.Files(["SvgTextDemo.cs"]).Result(SvgTextDemo),
            ["svg-animate"] = () => Markup.CodeSample.Files(["SvgAnimateDemo.cs"]).Result(SvgAnimateDemo),
            ["elements-text"] = () => Markup.CodeSample.Files(["ElementsTextDemo.cs"]).Result(ElementsTextDemo),
            ["elements-grouping"] = () => Markup.CodeSample.Files(["ElementsGroupingDemo.cs"]).Result(ElementsGroupingDemo),
            ["elements-sections"] = () => Markup.CodeSample.Files(["ElementsSectionsDemo.cs"]).Result(ElementsSectionsDemo),
            ["elements-forms"] = () => Markup.CodeSample.Files(["ElementsFormsDemo.cs"]).Result(ElementsFormsDemo),
            ["elements-tables"] = () => Markup.CodeSample.Files(["ElementsTablesDemo.cs"]).Result(ElementsTablesDemo),
            ["elements-media"] = () => Markup.CodeSample.Files(["ElementsMediaDemo.cs"]).Result(ElementsMediaDemo),
            ["elements-interactive"] = () => Markup.CodeSample.Files(["ElementsInteractiveDemo.cs"]).Result(ElementsInteractiveDemo),
            ["elements-metadata"] = () => Markup.CodeSample.Files(["ElementsMetadataDemo.cs"]).Result(ElementsMetadataDemo),

            // --- HTTP & files guide: the HttpClient+DI, file-upload and file-download example pages
            // folded into docs/http-and-files.md as inline live demos. ---
            ["data-http-register"] = () => Markup.CodeSample
                .Files(["HttpRegisterDemo.cs"])
                .Notes("Relative URLs require BaseAddress. WasmHostBuilder.BaseAddress is the app root (and carries "
                + "any sub-path) — read it lazily inside the factory so it fires after the JS module imports.")
                .Result(HttpRegisterDemo),
            ["data-http-fetch"] = () => Markup.CodeSample
                .Files(["HttpFetchDemo.cs", "HttpJsonContext.cs"])
                .Notes("OnMount runs once on first render. The framework's async lifecycle handler triggers a "
                + "re-render when the awaited task completes. Component.CancellationToken cancels on unmount — "
                + "navigate away mid-fetch and the in-flight request aborts.")
                .Result(HttpFetchDemo),
            ["data-upload"] = () => Markup.CodeSample
                .Files(["UploadDemo.cs"])
                .Notes("The handler runs once per change event. IRaskFile is only valid while the handler is on the "
                + "stack — read whatever you need (bytes, metadata) before returning. The same component code "
                + "runs unchanged on both hosts.")
                .Result(UploadDemo),
            ["data-download"] = () => Markup.CodeSample
                .Files(["DownloadDemo.cs"])
                .Notes("Download.File must be called from an event handler — outside that scope it throws, "
                + "because there's no live render round-trip to attach the download to. The handler can do "
                + "other state changes too (here, bump a counter); both ship in the same render.")
                .Result(DownloadDemo),

            // PDF guide: a Flux report and the PDF Rask.Pdf printed from it (docs/pdf.md).
            ["pdf-report"] = () => Markup.CodeSample
                .Files(["RefundReport.cs", "PdfDemo.cs"])
                .Notes("The report is an ordinary component written with Flux pieces. On a server, "
                + "Pdf.From(Routes.RefundReportPage()) renders it as its first GET would, for the user who clicked, and "
                + "prints it with headless Chromium: the table heading repeats on every page by itself. rask.sh is "
                + "static files, so the button downloads the PDF Rask.Pdf printed from this very component.")
                .Result(PdfDemo),

            // --- Components-group example pages folded into their existing guides (part 1). ---
            // Events → composition.md (the GlobalEventHandlers surface).
            ["events"] = () => Markup.CodeSample
                .Files(["EventsDemo.cs"])
                .Notes("Every handler just mutates a field; the framework re-renders the component that owns the "
                + "callback, so the readouts update on their own. MouseEvent carries button/coords/modifiers, "
                + "WheelEvent adds deltas, ClipboardEvent the pasted text. "
                + "KeyboardEvent's Key and Code compare against Keys.Escape / Codes.KeyQ, UI Events' values as "
                + "generated constants. One Callback per event takes a sync or an async handler: one name, one slot.")
                .Result(EventsDemo),
            ["events-click"] = () => Markup.CodeSample.Files(["EventsClickDemo.cs"]).Result(EventsClickDemo),
            ["events-input"] = () => Markup.CodeSample.Files(["EventsInputDemo.cs"]).Result(EventsInputDemo),
            ["events-select"] = () => Markup.CodeSample.Files(["EventsSelectDemo.cs"]).Result(EventsSelectDemo),
            ["events-form"] = () => Markup.CodeSample
                .Files(["EventsFormDemo.cs"])
                .Notes("OnAnySubmit receives a FormData object collected from all named form fields.")
                .Result(EventsFormDemo),
            // User & auth → authentication.md (imperative gate + declarative Authorize).
            ["auth-user-gate"] = () => Markup.CodeSample
                .Files(["UserGateDemo.cs"])
                .Notes("The principal resolves from the IUserProvider in scope. A component that gates on the user "
                + "subscribes to the provider's Changed event — the same pattern sidebars use for RouteState — "
                + "so it re-renders when the principal changes.")
                .Result(UserGateDemo),
            ["auth-authorize"] = () => Markup.CodeSample
                .Files(["AuthorizeDemo.cs"])
                .Notes("Authorize(roles) shows its content (or Authorized) to the user it admits, Forbidden to a signed-in "
                + "user it refuses, NotSignedIn to an anonymous visitor, off the same IUserProvider. Roles and the sign-in "
                + "are answered at once (no flicker); a policy resolves in the background behind Checking. "
                + "Authorize(product, nameof(Product.Mark)) asks the aggregate write's own [Authorize]. "
                + "For whole-page gating use [Authorize] on the page instead.")
                .Result(AuthorizeDemo),

            // --- User components (chain generation) → getting-started.md §6 (its /components page folded in). ---
            ["components-greeting"] = () => Markup.CodeSample
                .Files(["ComponentsGreetingDemo.cs", "Greeting.cs"])
                .Notes("Non-nullable property without an initializer → required chain step. Nullable property "
                + "→ optional step, null when unset. Property with a constant initializer → optional step "
                + "defaulting to it.")
                .Result(ComponentsGreetingDemo),
            ["components-di"] = () => Markup.CodeSample
                .Files(["ComponentsDiDemo.cs", "WeatherCard.cs", "WeatherJsonContext.cs"])
                .Notes("Inject services (HttpClient/RouteState) through the constructor, never as a public "
                + "settable property — that would become a required chain step. Constructor params resolve from DI; only public "
                + "settable properties become chain steps."),
            ["components-skipfactory"] = () => Markup.CodeSample
                .Files(["ComponentsSkipFactoryDemo.cs", "SkipFactoryCounter.cs"])
                .Notes("[SkipFactory] keeps a property settable in code while leaving it out of the generated chain. "
                + "The counter below started at 7 — click it and the state persists across re-renders.")
                .Result(ComponentsSkipFactoryDemo),
        };

    // Whether a demo key is registered (guides referencing an unknown key render a visible warning
    // and fail the registry-integrity unit test).
    public static bool Contains(string key) => Map.ContainsKey(key);

    // Builds a fresh instance of the demo. Must be called during render (LiveRenderContext ambient).
    public static Component Build(string key) => Map[key]();

    // All registered keys — used by the integrity test to assert no demo is orphaned.
    public static IReadOnlyCollection<string> Keys => (IReadOnlyCollection<string>)Map.Keys;
}
