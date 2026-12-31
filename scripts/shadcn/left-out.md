What shadcn's pages say and the kit's do not, under the rule of prose.cs or docs.cs that left it out. Written by generate.cs.

## A block of code that ButtonGroupText is drawn as Label

- button-group: import { ButtonGroupText } from "@/components/ui/button-group" import { Label } from "@/components/ui/label"  export function ButtonGroupTextDemo() {   return (     <ButtonGroup>       <ButtonGroupText render={<Label htmlFor="name" />}>Text</ButtonGroupText>       <Input placeholder="Type something here..." id="name" />     </ButtonGroup>   ) }

## A block of code that SidebarGroupLabel is drawn as CollapsibleTrigger

- sidebar: <Collapsible defaultOpen className="group/collapsible">   <SidebarGroup>     <SidebarGroupLabel render={<CollapsibleTrigger />}>       Help       <ChevronDown className="ml-auto transition-transform group-data-open/collapsible:rotate-180" />     </SidebarGroupLabel>     <CollapsibleContent>       <SidebarGroupContent />     </CollapsibleContent>   </SidebarGroup> </Collapsible>

## A block of code that ToggleGroup takes type

- toggle-group: <ToggleGroup type="single">   <ToggleGroupItem value="a">A</ToggleGroupItem>   <ToggleGroupItem value="b">B</ToggleGroupItem>   <ToggleGroupItem value="c">C</ToggleGroupItem> </ToggleGroup>

## A block of code that calls toggleSidebar

- sidebar: import { useSidebar } from "@/components/ui/sidebar"  export function CustomTrigger() {   const { toggleSidebar } = useSidebar()    return <button onClick={toggleSidebar}>Toggle Sidebar</button> }

## A block of code that can't be read: ✘ [ERROR] Unexpected closing fragment tag does not match opening "DrawerContent" tag

    <stdin>:3:44:
      3 │ return (<><DrawerContent className="w-96"></>)
        │                                             ^
        ╵                                             DrawerContent

  The opening "DrawerContent" tag is here:

    <stdin>:3:11:
      3 │ return (<><DrawerContent className="w-96"></>)
        ╵            ~~~~~~~~~~~~~

✘ [ERROR] The character "}" is not valid inside a JSX element

    <stdin>:4:0:
      4 │ }
        │ ^
        ╵ {'}'}

  Did you mean to escape it as "{'}'}" instead?

✘ [ERROR] Unexpected end of file before a closing fragment tag

    <stdin>:4:1:
      4 │ }
        │  ^
        ╵  </>

  The opening fragment tag is here:

    <stdin>:3:9:
      3 │ return (<><DrawerContent className="w-96"></>)
        ╵          ^

3 errors


- drawer: <DrawerContent className="w-96">

## A block of code that can't be read: ✘ [ERROR] Unexpected closing fragment tag does not match opening "DrawerContent" tag

    <stdin>:3:48:
      3 │ return (<><DrawerContent className="h-[50vh]"></>)
        │                                                 ^
        ╵                                                 DrawerContent

  The opening "DrawerContent" tag is here:

    <stdin>:3:11:
      3 │ return (<><DrawerContent className="h-[50vh]"></>)
        ╵            ~~~~~~~~~~~~~

✘ [ERROR] The character "}" is not valid inside a JSX element

    <stdin>:4:0:
      4 │ }
        │ ^
        ╵ {'}'}

  Did you mean to escape it as "{'}'}" instead?

✘ [ERROR] Unexpected end of file before a closing fragment tag

    <stdin>:4:1:
      4 │ }
        │  ^
        ╵  </>

  The opening fragment tag is here:

    <stdin>:3:9:
      3 │ return (<><DrawerContent className="h-[50vh]"></>)
        ╵          ^

3 errors


- drawer: <DrawerContent className="h-[50vh]">

## A block of code that can't be read: ✘ [ERROR] Unexpected closing fragment tag does not match opening "DrawerContent" tag

    <stdin>:3:97:
      3 │ ...me="data-[swipe-axis=y]:max-h-[50vh] data-[swipe-axis=x]:w-96"></>)
        │                                                                     ^
        ╵                                                                     DrawerContent

  The opening "DrawerContent" tag is here:

    <stdin>:3:11:
      3 │ return (<><DrawerContent className="data-[swipe-axis=y]:max-h-[50vh...
        ╵            ~~~~~~~~~~~~~

✘ [ERROR] The character "}" is not valid inside a JSX element

    <stdin>:4:0:
      4 │ }
        │ ^
        ╵ {'}'}

  Did you mean to escape it as "{'}'}" instead?

✘ [ERROR] Unexpected end of file before a closing fragment tag

    <stdin>:4:1:
      4 │ }
        │  ^
        ╵  </>

  The opening fragment tag is here:

    <stdin>:3:9:
      3 │ return (<><DrawerContent className="data-[swipe-axis=y]:max-h-[50vh...
        ╵          ^

3 errors


- drawer: <DrawerContent className="data-[swipe-axis=y]:max-h-[50vh] data-[swipe-axis=x]:w-96">

## A block of code that holds MemberExpression

- field: <FieldError errors={errors.username} />

## A block of code that holds children

- sidebar: <SidebarProvider>   <Sidebar variant="inset" />   <SidebarInset>     <main>{children}</main>   </SidebarInset> </SidebarProvider>

## A block of code that holds projects

- sidebar: <SidebarMenu>   {projects.map((project) => (     <SidebarMenuItem key={project.name}>       <SidebarMenuButton render={<a href={project.url} />}>         <project.icon />         <span>{project.name}</span>       </SidebarMenuButton>     </SidebarMenuItem>   ))} </SidebarMenu>

## A block of code that keeps UnaryExpression

- calendar: export function CalendarWithTimezone() {   const [date, setDate] = React.useState<Date | undefined>(undefined)   const [timeZone, setTimeZone] = React.useState<string | undefined>(undefined)    React.useEffect(() => {     setTimeZone(Intl.DateTimeFormat().resolvedOptions().timeZone)   }, [])    return (     <Calendar       mode="single"       selected={date}       onSelect={setDate}       timeZone={timeZone}     />   ) }

## A block of code that needs AppSidebar

- sidebar: import { SidebarProvider, SidebarTrigger } from "@/components/ui/sidebar" import { AppSidebar } from "@/components/app-sidebar"  export default function Layout({ children }: { children: React.ReactNode }) {   return (     <SidebarProvider>       <AppSidebar />       <main>         <SidebarTrigger />         {children}       </main>     </SidebarProvider>   ) }

## A block of code that needs User2

- sidebar: <Sidebar>   <SidebarFooter>     <SidebarMenu>       <SidebarMenuItem>         <SidebarMenuButton>           <User2 /> Username         </SidebarMenuButton>       </SidebarMenuItem>     </SidebarMenu>   </SidebarFooter> </Sidebar>

## A block of code that returns no element

- sidebar: const SIDEBAR_WIDTH = "16rem" const SIDEBAR_WIDTH_MOBILE = "18rem"
- sidebar: const SIDEBAR_KEYBOARD_SHORTCUT = "b"
- sidebar: import { useSidebar } from "@/components/ui/sidebar"  export function AppSidebar() {   const {     state,     open,     setOpen,     openMobile,     setOpenMobile,     isMobile,     toggleSidebar,   } = useSidebar() }
- toast: toast.add({   title: "Event created",   description: "Sunday, December 3 at 9:00 AM", })
- toast: const id = toast.add({   title: "Event created",   actionProps: {     children: "Undo",     onClick() {       toast.close(id)     },   }, })

## A block of code that shows more than one function

- spinner: import { cn } from "cn" import { LoaderIcon } from "lucide-react"  function Spinner({ className, ...props }: React.ComponentProps<"svg">) {   return (     <LoaderIcon       role="status"       aria-label="Loading"       className={cn("size-4 animate-spin", className)}       {...props}     />   ) }  export { Spinner }

## A hook of React's

- calendar: The timezone is detected using `Intl.DateTimeFormat().resolvedOptions().timeZone` inside a `useEffect` to ensure compatibility with server-side rendering.
- sidebar: The `useSidebar` hook is used to control the sidebar.

## A page of shadcn's about React's form libraries or its other sites

- collapsible: In a conversation, this is the [File Tree](/docs/ai-elements/base/file-tree) pattern.

## A picture of shadcn's site

- sidebar: Sidebar Structure
- sidebar: Sidebar Menu

## A prop no step of Rask's stands for

- button-group: Control the size of buttons using the `size` prop on individual buttons.
- combobox: Use the `autoHighlight` prop to automatically highlight the first item on filter.
- calendar: Use the `mode="range"` prop to enable range selection.
- sidebar: For multiple sidebars in your application, you can use the `--sidebar-width` and `--sidebar-width-mobile` CSS variables in the `style` prop.

## A slot shadcn's CSS looks for

- input-group: Add the `data-slot="input-group-control"` attribute to your custom input for automatic focus state handling.
- input-group: This component has the input group styles pre-applied and uses the unified `data-slot="input-group-control"` for focus state handling.
- input-group: This component has the textarea group styles pre-applied and uses the unified `data-slot="input-group-control"` for focus state handling.

## A table of React's props: the reference is made of the C# members

- button: | Prop      | Type                                                                                 | Default     |
- input-group: | Prop        | Type     | Default |
- input-group: | Prop        | Type                                                             | Default          |
- input-group: | Prop        | Type                                                                          | Default   |
- input-group: | Prop        | Type     | Default |
- input-group: | Prop        | Type     | Default |
- button-group: | Prop          | Type                         | Default        |
- button-group: | Prop     | Type                 | Default |
- button-group: | Prop          | Type                         | Default      |
- field: | Prop        | Type     | Default |
- field: | Prop        | Type     | Default |
- field: | Prop           | Type                                         | Default      |
- field: | Prop        | Type                  | Default    |
- field: | Prop        | Type     | Default |
- field: | Prop        | Type     | Default |
- field: | Prop        | Type     | Default |
- field: | Prop        | Type     | Default |
- field: | Prop        | Type     | Default |
- field: | Prop        | Type                                       | Default |
- empty: | Prop        | Type     | Default |
- empty: | Prop        | Type     | Default |
- empty: | Prop        | Type                  | Default   |
- empty: | Prop        | Type     | Default |
- empty: | Prop        | Type     | Default |
- empty: | Prop        | Type     | Default |
- badge: | Prop        | Type                                                                          | Default     |
- alert: | Prop      | Type                         | Default     |
- alert: | Prop        | Type     | Default |
- alert: | Prop        | Type     | Default |
- alert: | Prop        | Type     | Default |
- card: | Prop        | Type                | Default     |
- card: | Prop        | Type     | Default |
- card: | Prop        | Type     | Default |
- card: | Prop        | Type     | Default |
- card: | Prop        | Type     | Default |
- card: | Prop        | Type     | Default |
- card: | Prop        | Type     | Default |
- breadcrumb: | Prop        | Type     | Default |
- breadcrumb: | Prop        | Type     | Default |
- breadcrumb: | Prop        | Type     | Default |
- breadcrumb: | Prop        | Type     | Default |
- breadcrumb: | Prop        | Type     | Default |
- breadcrumb: | Prop        | Type              | Default |
- breadcrumb: | Prop        | Type     | Default |
- item: | Prop      | Type                                | Default     |
- item: | Prop      | Type                             | Default     |
- kbd: | Prop        | Type     | Default |
- kbd: | Prop        | Type     | Default |
- native-select: | Prop       | Type      | Default |
- native-select: | Prop       | Type      | Default |
- avatar: | Prop        | Type                        | Default     |
- avatar: | Prop        | Type     | Default |
- avatar: | Prop        | Type     | Default |
- avatar: | Prop        | Type     | Default |
- avatar: | Prop        | Type     | Default |
- avatar: | Prop        | Type     | Default |
- aspect-ratio: | Prop        | Type     | Default | Required |
- sidebar: | Name           | Type                      | Description                                  |
- sidebar: | Property      | Type                              | Description                       |
- sidebar: | Prop        | Description                                                  |
- sidebar: | Property        | Type                      | Description                                   |

## Drawing one element as another: in Rask an address makes a link, and a trigger holds its button

- button: You can use the `buttonVariants` helper to make a link look like a button.
- button: **Do not use `<Button render={<a />} nativeButton={false} />` for links.**
- button: Use `buttonVariants` with a plain `<a>` tag instead.
- button-group: Use the `render` prop to render a custom component as the text, for example a label.
- combobox: You can trigger the combobox from a button or any other component by using the `render` prop.
- badge: Use the `render` prop to render a link as a badge.
- breadcrumb: To use a custom link component from your routing library, you can use the `render` prop on `<BreadcrumbLink />`.
- item: Use the `render` prop to render the item as a link.
- sidebar: By default, the `SidebarMenuButton` renders a button but you can use the `render` prop to render a different component such as a `Link` or an `a` tag.
- navigation-menu: Use the `render` prop to compose a custom link component such as Next.js `Link`.

## Props handed on to Base UI

- button: The Base UI `Button` component always applies `role="button"`, which overrides the semantic link role on `<a>` elements.
- input-group: All other props are passed through to the underlying `<Input />` component.
- input-group: All other props are passed through to the underlying `<Textarea />` component.
- avatar: It accepts all Base UI Avatar Image props.
- avatar: It accepts all Base UI Avatar Fallback props.
- drawer: `DrawerContent` composes the portal, overlay, viewport, and popup from Base UI. For lower-level control, `DrawerPortal`, `DrawerOverlay`, and `DrawerSwipeHandle` are also exported.

## State kept in a pair of props: in Rask a member is bound

- field: See the [Form](/docs/forms) documentation for building forms with the `Field` component and [React Hook Form](/docs/forms/react-hook-form), [Tanstack Form](/docs/forms/tanstack-form), or [Formisch](/docs/forms/formisch).
- field: Accessible error container that accepts children or an `errors` array (e.g., from `react-hook-form`).
- field: When the `errors` array contains multiple messages, the component renders a list automatically.
- checkbox: Use `defaultChecked` for uncontrolled checkboxes, or `checked` and `onCheckedChange` to control the state.
- collapsible: Use the `open` and `onOpenChange` props to control the state.
- input-otp: Use the `value` and `onChange` props to control the input value.
- sidebar: Use the `open` and `onOpenChange` props to control the sidebar.

## The documentation of the library under shadcn's component

- table: Combine it with [@tanstack/react-table](https://tanstack.com/table/latest) to create tables with sorting, filtering and pagination.
- calendar: See the [React DayPicker](https://react-day-picker.js.org) documentation for more information.
- calendar: The `Calendar` component is built on top of [React DayPicker](https://react-day-picker.js.org).
- avatar: For more information about Base UI Avatar props, see the [Base UI documentation](https://base-ui.com/react/components/avatar#api-reference).
- aspect-ratio: For more information, see the [Base UI documentation](https://base-ui.com/react/components/aspect-ratio#api-reference).
- input-otp: Input OTP is built on top of [input-otp](https://github.com/guilhermerodz/input-otp) by [@guilherme_rodz](https://twitter.com/guilherme_rodz).
- command: The `<Command />` component uses the [`cmdk`](https://github.com/dip/cmdk) component by [Dip](https://www.dip.org/).
- drawer: The drawer component now uses [Base UI](https://base-ui.com/react/components/drawer) instead of Vaul.
- date-picker: See the [React DayPicker](https://react-day-picker.js.org) documentation for more information.
- date-picker: This component uses the `chrono-node` library to parse natural language dates.

## The file shadcn's CLI copies into an app: Rask's parts come in a package

- sidebar: If you have a single sidebar in your application, you can use the `SIDEBAR_WIDTH` and `SIDEBAR_WIDTH_MOBILE` variables in `sidebar.tsx` to set the width of the sidebar.

## The space around an icon or a spinner: in Rask its place among the children says it

- button: Remember to add the `data-icon="inline-start"` or `data-icon="inline-end"` attribute to the icon for the correct spacing.
- button: Remember to add the `data-icon="inline-start"` or `data-icon="inline-end"` attribute to the spinner for the correct spacing.
- badge: Use `data-icon="inline-start"` to render the icon on the left and `data-icon="inline-end"` to render the icon on the right.
- badge: Remember to add the `data-icon="inline-start"` or `data-icon="inline-end"` prop to the spinner.
- spinner: Place the `<Spinner />` before the label with `data-icon="inline-start"` for a start position, or after the label with `data-icon="inline-end"` for an end position.
- spinner: Place the `<Spinner />` before the label with `data-icon="inline-start"` for a start position, or after the label with `data-icon="inline-end"` for an end position.

## Time zones and hydration: a day in Rask is a DateOnly

- calendar: The Calendar component accepts a `timeZone` prop to ensure dates are displayed and selected in the user's local timezone.
- calendar: **Note:** If you notice a selected date offset (for example, selecting the 20th highlights the 19th), make sure the `timeZone` prop is set to the user's local timezone.
- calendar: Detecting the timezone during render would cause hydration mismatches, as the server and client may be in different timezones.

## What a control and its field are marked with: in Rask the form marks them

- input: To style the disabled state, add the `data-disabled` attribute to the `Field` component.
- input: Use the `aria-invalid` prop to mark the input as invalid.
- input: To style the invalid state, add the `data-invalid` attribute to the `Field` component.
- textarea: To style the disabled state, add the `data-disabled` attribute to the `Field` component.
- textarea: Use the `aria-invalid` prop to mark the textarea as invalid.
- textarea: To style the invalid state, add the `data-invalid` attribute to the `Field` component.
- field: Add `data-invalid` to `Field` to switch the entire block into an error state.
- field: Add `aria-invalid` on the input itself for assistive technologies.
- select: Add the `data-invalid` attribute to the `Field` component and the `aria-invalid` attribute to the `SelectTrigger` component to show an error state.
- combobox: Use the `aria-invalid` prop to make the combobox invalid.
- checkbox: Set `aria-invalid` on the checkbox and `data-invalid` on the field wrapper to show the invalid styles.
- checkbox: Use the `disabled` prop to prevent interaction and add the `data-disabled` attribute to the `<Field>` component for disabled styles.
- switch: Add the `data-disabled` prop to the `Field` component for styling.
- switch: Add the `aria-invalid` prop to the `Switch` component to indicate an invalid state.
- switch: Add the `data-invalid` prop to the `Field` component for styling.
- radio-group: Use `aria-invalid` on `RadioGroupItem` and `data-invalid` on `Field` to show validation errors.
- native-select: Use `aria-invalid` to show validation errors and the `data-invalid` attribute to the `Field` component for styling.
- input-otp: Use `aria-invalid` on the slots to show an error state.

## What a toast is, said in an object: in Rask it is the method that says it, Toast.Success, and the steps after it

- toast: Set the `type` option to render a status icon.
- toast: The built-in renderer recognizes `success`, `info`, `warning`, `error`, and `loading`.
- toast: Pass button props with `actionProps` to render an action.
