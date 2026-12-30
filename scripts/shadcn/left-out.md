What shadcn's pages say and the kit's do not, under the rule of prose.cs or docs.cs that left it out. Written by generate.cs.

## A block of code that calls toggleSidebar

- sidebar: import { useSidebar } from "@/components/ui/sidebar"  export function CustomTrigger() {   const { toggleSidebar } = useSidebar()    return <button onClick={toggleSidebar}>Toggle Sidebar</button> }

## A block of code that holds MemberExpression

- field: <FieldError errors={errors.username} />

## A block of code that holds projects

- sidebar: <SidebarMenu>   {projects.map((project) => (     <SidebarMenuItem key={project.name}>       <SidebarMenuButton render={<a href={project.url} />}>         <project.icon />         <span>{project.name}</span>       </SidebarMenuButton>     </SidebarMenuItem>   ))} </SidebarMenu>

## A block of code that keeps UnaryExpression

- calendar: export function CalendarWithTimezone() {   const [date, setDate] = React.useState<Date | undefined>(undefined)   const [timeZone, setTimeZone] = React.useState<string | undefined>(undefined)    React.useEffect(() => {     setTimeZone(Intl.DateTimeFormat().resolvedOptions().timeZone)   }, [])    return (     <Calendar       mode="single"       selected={date}       onSelect={setDate}       timeZone={timeZone}     />   ) }

## A block of code that needs AppSidebar

- sidebar: import { SidebarProvider, SidebarTrigger } from "@/components/ui/sidebar" import { AppSidebar } from "@/components/app-sidebar"  export default function Layout({ children }: { children: React.ReactNode }) {   return (     <SidebarProvider>       <AppSidebar />       <main>         <SidebarTrigger />         {children}       </main>     </SidebarProvider>   ) }

## A block of code that returns no element

- sidebar: const SIDEBAR_WIDTH = "16rem" const SIDEBAR_WIDTH_MOBILE = "18rem"
- sidebar: const SIDEBAR_KEYBOARD_SHORTCUT = "b"
- sidebar: import { useSidebar } from "@/components/ui/sidebar"  export function AppSidebar() {   const {     state,     open,     setOpen,     openMobile,     setOpenMobile,     isMobile,     toggleSidebar,   } = useSidebar() }

## A block of code that shows more than one function

- spinner: import { cn } from "cn" import { LoaderIcon } from "lucide-react"  function Spinner({ className, ...props }: React.ComponentProps<"svg">) {   return (     <LoaderIcon       role="status"       aria-label="Loading"       className={cn("size-4 animate-spin", className)}       {...props}     />   ) }  export { Spinner }

## A hook of React's

- calendar: The timezone is detected using `Intl.DateTimeFormat().resolvedOptions().timeZone` inside a `useEffect` to ensure compatibility with server-side rendering.
- sidebar: The `useSidebar` hook is used to control the sidebar.

## A page of shadcn's about React's form libraries or its other sites

- collapsible: In a conversation, this is the [File Tree](/docs/ai-elements/base/file-tree) pattern.
- sidebar: [Browse the Blocks Library](/blocks).
- table: You can also see an example of a data table in the [Tasks](/examples/tasks) demo.

## A picture of shadcn's site

- sidebar: Sidebar Structure
- sidebar: Sidebar Menu

## A prop no step of Rask's stands for

- button-group: Control the size of buttons using the `size` prop on individual buttons.
- calendar: Use the `mode="range"` prop to enable range selection.
- combobox: Use the `autoHighlight` prop to automatically highlight the first item on filter.
- sidebar: For multiple sidebars in your application, you can use the `--sidebar-width` and `--sidebar-width-mobile` CSS variables in the `style` prop.

## A slot shadcn's CSS looks for

- input-group: Add the `data-slot="input-group-control"` attribute to your custom input for automatic focus state handling.
- input-group: This component has the input group styles pre-applied and uses the unified `data-slot="input-group-control"` for focus state handling.
- input-group: This component has the textarea group styles pre-applied and uses the unified `data-slot="input-group-control"` for focus state handling.

## A table of React's props: the reference is made of the C# members

- alert: | Prop      | Type                         | Default     |
- alert: | Prop        | Type     | Default |
- alert: | Prop        | Type     | Default |
- alert: | Prop        | Type     | Default |
- aspect-ratio: | Prop        | Type     | Default | Required |
- avatar: | Prop        | Type                        | Default     |
- avatar: | Prop        | Type     | Default |
- avatar: | Prop        | Type     | Default |
- avatar: | Prop        | Type     | Default |
- avatar: | Prop        | Type     | Default |
- avatar: | Prop        | Type     | Default |
- badge: | Prop        | Type                                                                          | Default     |
- breadcrumb: | Prop        | Type     | Default |
- breadcrumb: | Prop        | Type     | Default |
- breadcrumb: | Prop        | Type     | Default |
- breadcrumb: | Prop        | Type     | Default |
- breadcrumb: | Prop        | Type     | Default |
- breadcrumb: | Prop        | Type              | Default |
- breadcrumb: | Prop        | Type     | Default |
- button: | Prop      | Type                                                                                 | Default     |
- button-group: | Prop          | Type                         | Default        |
- button-group: | Prop     | Type                 | Default |
- button-group: | Prop          | Type                         | Default      |
- card: | Prop        | Type                | Default     |
- card: | Prop        | Type     | Default |
- card: | Prop        | Type     | Default |
- card: | Prop        | Type     | Default |
- card: | Prop        | Type     | Default |
- card: | Prop        | Type     | Default |
- card: | Prop        | Type     | Default |
- empty: | Prop        | Type     | Default |
- empty: | Prop        | Type     | Default |
- empty: | Prop        | Type                  | Default   |
- empty: | Prop        | Type     | Default |
- empty: | Prop        | Type     | Default |
- empty: | Prop        | Type     | Default |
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
- input-group: | Prop        | Type     | Default |
- input-group: | Prop        | Type                                                             | Default          |
- input-group: | Prop        | Type                                                                          | Default   |
- input-group: | Prop        | Type     | Default |
- input-group: | Prop        | Type     | Default |
- item: | Prop      | Type                                | Default     |
- item: | Prop      | Type                             | Default     |
- kbd: | Prop        | Type     | Default |
- kbd: | Prop        | Type     | Default |
- native-select: | Prop       | Type      | Default |
- native-select: | Prop       | Type      | Default |
- sidebar: | Name           | Type                      | Description                                  |
- sidebar: | Property      | Type                              | Description                       |
- sidebar: | Prop        | Description                                                  |
- sidebar: | Property        | Type                      | Description                                   |

## Drawing one element as another: in Rask an address makes a link, and a trigger holds its button

- badge: Use the `render` prop to render a link as a badge.
- breadcrumb: To use a custom link component from your routing library, you can use the `render` prop on `<BreadcrumbLink />`.
- button: You can use the `buttonVariants` helper to make a link look like a button.
- button: **Do not use `<Button render={<a />} nativeButton={false} />` for links.**
- button: Use `buttonVariants` with a plain `<a>` tag instead.
- button-group: Use the `render` prop to render a custom component as the text, for example a label.
- combobox: You can trigger the combobox from a button or any other component by using the `render` prop.
- item: Use the `render` prop to render the item as a link.
- sidebar: By default, the `SidebarMenuButton` renders a button but you can use the `render` prop to render a different component such as a `Link` or an `a` tag.

## Props handed on to Base UI

- avatar: It accepts all Base UI Avatar Image props.
- avatar: It accepts all Base UI Avatar Fallback props.
- button: The Base UI `Button` component always applies `role="button"`, which overrides the semantic link role on `<a>` elements.
- input-group: All other props are passed through to the underlying `<Input />` component.
- input-group: All other props are passed through to the underlying `<Textarea />` component.

## State kept in a pair of props: in Rask a member is bound

- checkbox: Use `defaultChecked` for uncontrolled checkboxes, or `checked` and `onCheckedChange` to control the state.
- collapsible: Use the `open` and `onOpenChange` props to control the state.
- field: See the [Form](/docs/forms) documentation for building forms with the `Field` component and [React Hook Form](/docs/forms/react-hook-form), [Tanstack Form](/docs/forms/tanstack-form), or [Formisch](/docs/forms/formisch).
- field: Accessible error container that accepts children or an `errors` array (e.g., from `react-hook-form`).
- field: When the `errors` array contains multiple messages, the component renders a list automatically.
- input-otp: Use the `value` and `onChange` props to control the input value.
- sidebar: Use the `open` and `onOpenChange` props to control the sidebar.

## The documentation of the library under shadcn's component

- aspect-ratio: For more information, see the [Base UI documentation](https://base-ui.com/react/components/aspect-ratio#api-reference).
- avatar: For more information about Base UI Avatar props, see the [Base UI documentation](https://base-ui.com/react/components/avatar#api-reference).
- calendar: See the [React DayPicker](https://react-day-picker.js.org) documentation for more information.
- calendar: The `Calendar` component is built on top of [React DayPicker](https://react-day-picker.js.org).
- command: The `<Command />` component uses the [`cmdk`](https://github.com/dip/cmdk) component by [Dip](https://www.dip.org/).
- date-picker: See the [React DayPicker](https://react-day-picker.js.org) documentation for more information.
- date-picker: This component uses the `chrono-node` library to parse natural language dates.
- input-otp: Input OTP is built on top of [input-otp](https://github.com/guilhermerodz/input-otp) by [@guilherme_rodz](https://twitter.com/guilherme_rodz).
- table: Combine it with [@tanstack/react-table](https://tanstack.com/table/latest) to create tables with sorting, filtering and pagination.

## The file shadcn's CLI copies into an app: Rask's parts come in a package

- sidebar: If you have a single sidebar in your application, you can use the `SIDEBAR_WIDTH` and `SIDEBAR_WIDTH_MOBILE` variables in `sidebar.tsx` to set the width of the sidebar.

## The space around an icon or a spinner: in Rask its place among the children says it

- badge: Use `data-icon="inline-start"` to render the icon on the left and `data-icon="inline-end"` to render the icon on the right.
- badge: Remember to add the `data-icon="inline-start"` or `data-icon="inline-end"` prop to the spinner.
- button: Remember to add the `data-icon="inline-start"` or `data-icon="inline-end"` attribute to the icon for the correct spacing.
- button: Remember to add the `data-icon="inline-start"` or `data-icon="inline-end"` attribute to the spinner for the correct spacing.
- spinner: Place the `<Spinner />` before the label with `data-icon="inline-start"` for a start position, or after the label with `data-icon="inline-end"` for an end position.
- spinner: Place the `<Spinner />` before the label with `data-icon="inline-start"` for a start position, or after the label with `data-icon="inline-end"` for an end position.

## Time zones and hydration: a day in Rask is a DateOnly

- calendar: The Calendar component accepts a `timeZone` prop to ensure dates are displayed and selected in the user's local timezone.
- calendar: **Note:** If you notice a selected date offset (for example, selecting the 20th highlights the 19th), make sure the `timeZone` prop is set to the user's local timezone.
- calendar: Detecting the timezone during render would cause hydration mismatches, as the server and client may be in different timezones.

## What a control and its field are marked with: in Rask the form marks them

- checkbox: Set `aria-invalid` on the checkbox and `data-invalid` on the field wrapper to show the invalid styles.
- checkbox: Use the `disabled` prop to prevent interaction and add the `data-disabled` attribute to the `<Field>` component for disabled styles.
- combobox: Use the `aria-invalid` prop to make the combobox invalid.
- field: Add `data-invalid` to `Field` to switch the entire block into an error state.
- field: Add `aria-invalid` on the input itself for assistive technologies.
- input: To style the disabled state, add the `data-disabled` attribute to the `Field` component.
- input: Use the `aria-invalid` prop to mark the input as invalid.
- input: To style the invalid state, add the `data-invalid` attribute to the `Field` component.
- input-otp: Use `aria-invalid` on the slots to show an error state.
- native-select: Use `aria-invalid` to show validation errors and the `data-invalid` attribute to the `Field` component for styling.
- radio-group: Use `aria-invalid` on `RadioGroupItem` and `data-invalid` on `Field` to show validation errors.
- select: Add the `data-invalid` attribute to the `Field` component and the `aria-invalid` attribute to the `SelectTrigger` component to show an error state.
- switch: Add the `data-disabled` prop to the `Field` component for styling.
- switch: Add the `aria-invalid` prop to the `Switch` component to indicate an invalid state.
- switch: Add the `data-invalid` prop to the `Field` component for styling.
- textarea: To style the disabled state, add the `data-disabled` attribute to the `Field` component.
- textarea: Use the `aria-invalid` prop to mark the textarea as invalid.
- textarea: To style the invalid state, add the `data-invalid` attribute to the `Field` component.
