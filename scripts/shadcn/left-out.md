What shadcn's pages say and the kit's do not, under the rule of prose.cs or docs.cs that left it out. Written by generate.cs.

## React's direction provider: in Rask the page says its direction, and every part reads it

- direction: The `DirectionProvider` component is used to set the text direction (`ltr` or `rtl`) for your application.
- direction: Here's a preview of the component in RTL mode.
- direction: Use the language selector to switch the language.
- direction: To see more examples, look for the RTL section on components pages.

## React's theme provider: in Rask the page's head begins with the script that knows the theme

- theming: See the [dark mode docs](/docs/dark-mode/next) for adding a theme provider and toggling the `.dark` class.
- dark-mode: Add the `ThemeProvider` to your root layout.

## A block of code that MessageScrollerItem takes messageId

- message-scroller: <MessageScrollerItem messageId="marcus-joined" scrollAnchor>   <Marker variant="separator">     <MarkerContent>Marcus joined the chat</MarkerContent>   </Marker> </MessageScrollerItem>

## A block of code that MessageScrollerProvider takes autoScroll

- message-scroller: <MessageScrollerProvider autoScroll>   <MessageScroller>{/* streamed turns */}</MessageScroller> </MessageScrollerProvider>

## A block of code that MessageScrollerProvider takes defaultScrollPosition

- message-scroller: <MessageScrollerProvider defaultScrollPosition="last-anchor">   <MessageScroller>{/* transcript */}</MessageScroller> </MessageScrollerProvider>

## A block of code that MessageScrollerProvider takes scrollPreviousItemPeek

- message-scroller: // Keep 64px of the previous turn visible above the newly anchored row. <MessageScrollerProvider scrollPreviousItemPeek={64}>   <MessageScroller>{/* anchored turns */}</MessageScroller> </MessageScrollerProvider>

## A block of code that MessageScrollerViewport takes suppressHydrationWarning

- message-scroller: const scrollToEndScript = `(function () {   var viewport = document.getElementById("messages")   if (!viewport) {     return   }   viewport.scrollTop = viewport.scrollHeight   viewport.removeAttribute("data-pending-scroll") })()`  <MessageScroller>   <MessageScrollerViewport id="messages" suppressHydrationWarning>     <MessageScrollerContent>{/* transcript */}</MessageScrollerContent>   </MessageScrollerViewport>   <script dangerouslySetInnerHTML={{ __html: scrollToEndScript }} />   <MessageScrollerButton /> </MessageScroller>

## A block of code that calls onReply

- bubble: <Bubble variant="muted" align="end">   <BubbleContent render={<button type="button" onClick={onReply} />}>     I forgot my password   </BubbleContent> </Bubble>

## A block of code that calls toggleSidebar

- sidebar: import { useSidebar } from "@/components/ui/sidebar"  export function CustomTrigger() {   const { toggleSidebar } = useSidebar()    return <button onClick={toggleSidebar}>Toggle Sidebar</button> }

## A block of code that can't be read: ✘ [ERROR] Unexpected "export"

    <stdin>:2:0:
      2 │ export async function ServerCode({ code }: { code: string }) {
        ╵ ~~~~~~

1 error


- code-block: import { highlightCode } from "@/lib/highlighter"  export async function ServerCode({ code }: { code: string }) {   const lines = (await highlightCode(code, "tsx")) ?? code.split("\n")    return (     <CodeBlock>       <CodeBlockContent lineNumbers>         {lines.map((line, index) => (           <CodeBlockLine key={index}>{line}</CodeBlockLine>         ))}       </CodeBlockContent>     </CodeBlock>   ) }

## A block of code that can't be read: ✘ [ERROR] Unexpected "{"

    <stdin>:2:7:
      2 │ import { Monitor } from "lucide-react"
        ╵        ^

1 error


- chart: import { Monitor } from "lucide-react"  import { type ChartConfig } from "@/components/ui/chart"  const chartConfig = {   desktop: {     label: "Desktop",     icon: Monitor,     // A color like 'hsl(220, 98%, 61%)' or 'var(--color-name)'     color: "#2563eb",     // OR a theme object with 'light' and 'dark' keys     theme: {       light: "#2563eb",       dark: "#dc2626",     },   }, } satisfies ChartConfig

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
- message-scroller: // This tells the scroller to anchor the user's message for the next turn. <MessageScrollerItem   messageId={message.id}   scrollAnchor={message.role === "user"} />

## A block of code that holds ObjectExpression

- dark-mode: import { createContext, useContext, useEffect, useState } from "react"  type Theme = "dark" | "light" | "system"  type ThemeProviderProps = {   children: React.ReactNode   defaultTheme?: Theme   storageKey?: string }  type ThemeProviderState = {   theme: Theme   setTheme: (theme: Theme) => void }  const initialState: ThemeProviderState = {   theme: "system",   setTheme: () => null, }  const ThemeProviderContext = createContext<ThemeProviderState>(initialState)  export function ThemeProvider({   children,   defaultTheme = "system",   storageKey = "vite-ui-theme",   ...props }: ThemeProviderProps) {   const [theme, setTheme] = useState<Theme>(     () => (localStorage.getItem(storageKey) as Theme) || defaultTheme   )    useEffect(() => {     const root = window.document.documentElement      root.classList.remove("light", "dark")      if (theme === "system") {       const systemTheme = window.matchMedia("(prefers-color-scheme: dark)")         .matches         ? "dark"         : "light"        root.classList.add(systemTheme)       return     }      root.classList.add(theme)   }, [theme])    const value = {     theme,     setTheme: (theme: Theme) => {       localStorage.setItem(storageKey, theme)       setTheme(theme)     },   }    return (     <ThemeProviderContext.Provider {...props} value={value}>       {children}     </ThemeProviderContext.Provider>   ) }  export const useTheme = () => {   const context = useContext(ThemeProviderContext)    if (context === undefined)     throw new Error("useTheme must be used within a ThemeProvider")    return context }

## A block of code that holds chartConfig

- chart: <ChartContainer config={chartConfig} className="min-h-[200px] w-full">   <BarChart accessibilityLayer data={chartData}>     <CartesianGrid vertical={false} />     <Bar dataKey="desktop" fill="var(--color-desktop)" radius={4} />     <Bar dataKey="mobile" fill="var(--color-mobile)" radius={4} />   </BarChart> </ChartContainer>
- chart: <ChartContainer config={chartConfig} className="h-[200px] w-full">   <BarChart accessibilityLayer data={chartData}>     <CartesianGrid vertical={false} />     <XAxis       dataKey="month"       tickLine={false}       tickMargin={10}       axisLine={false}       tickFormatter={(value) => value.slice(0, 3)}     />     <Bar dataKey="desktop" fill="var(--color-desktop)" radius={4} />     <Bar dataKey="mobile" fill="var(--color-mobile)" radius={4} />   </BarChart> </ChartContainer>
- chart: <ChartContainer config={chartConfig} className="h-[200px] w-full">   <BarChart accessibilityLayer data={chartData}>     <CartesianGrid vertical={false} />     <XAxis       dataKey="month"       tickLine={false}       tickMargin={10}       axisLine={false}       tickFormatter={(value) => value.slice(0, 3)}     />     <ChartTooltip content={<ChartTooltipContent />} />     <Bar dataKey="desktop" fill="var(--color-desktop)" radius={4} />     <Bar dataKey="mobile" fill="var(--color-mobile)" radius={4} />   </BarChart> </ChartContainer>
- chart: <ChartContainer config={chartConfig} className="h-[200px] w-full">   <BarChart accessibilityLayer data={chartData}>     <CartesianGrid vertical={false} />     <XAxis       dataKey="month"       tickLine={false}       tickMargin={10}       axisLine={false}       tickFormatter={(value) => value.slice(0, 3)}     />     <ChartTooltip content={<ChartTooltipContent />} />     <ChartLegend content={<ChartLegendContent />} />     <Bar dataKey="desktop" fill="var(--color-desktop)" radius={4} />     <Bar dataKey="mobile" fill="var(--color-mobile)" radius={4} />   </BarChart> </ChartContainer>

## A block of code that holds data

- chart: import { Bar, BarChart } from "recharts"  import { ChartContainer, ChartTooltipContent } from "@/components/ui/chart"  export function MyChart() {   return (     <ChartContainer>       <BarChart data={data}>         <Bar dataKey="value" />         <ChartTooltip content={<ChartTooltipContent />} />       </BarChart>     </ChartContainer>   ) }

## A block of code that holds items

- questionnaire: <Questionnaire items={items} onSubmit={handleSubmit}>   <QuestionnaireProgress />   {items.map((question) => (     <QuestionnaireItem       key={question.name}       name={question.name}       required={question.required}     >       <QuestionnaireTitle>{question.prompt}</QuestionnaireTitle>       <QuestionnaireDescription>         {question.description}       </QuestionnaireDescription>       <QuestionnaireChoices>         {question.choices.map((choice) => (           <QuestionnaireChoice key={choice.value} value={choice.value}>             <span className="font-medium">{choice.label}</span>             {"description" in choice ? (               <span className="text-muted-foreground">                 {choice.description}               </span>             ) : null}           </QuestionnaireChoice>         ))}         {"input" in question ? (           <QuestionnaireInput             aria-label={question.input.label}             placeholder={question.input.placeholder}           />         ) : null}       </QuestionnaireChoices>       <QuestionnaireError />     </QuestionnaireItem>   ))}   <QuestionnaireActions>     <QuestionnairePrevious />     <QuestionnaireSkip />     <QuestionnaireNext />     <QuestionnaireSubmit />   </QuestionnaireActions> </Questionnaire>

## A block of code that holds messages

- message-scroller: <MessageScrollerProvider>   <MessageScroller>     <MessageScrollerViewport>       <MessageScrollerContent>         {messages.map((message) => (           <MessageScrollerItem             key={message.id}             messageId={message.id}             scrollAnchor={message.role === "user"}           >             <Message />           </MessageScrollerItem>         ))}       </MessageScrollerContent>     </MessageScrollerViewport>     <MessageScrollerButton />   </MessageScroller> </MessageScrollerProvider>

## A block of code that holds projects

- sidebar: <SidebarMenu>   {projects.map((project) => (     <SidebarMenuItem key={project.name}>       <SidebarMenuButton render={<a href={project.url} />}>         <project.icon />         <span>{project.name}</span>       </SidebarMenuButton>     </SidebarMenuItem>   ))} </SidebarMenu>

## A block of code that holds status

- message-scroller: <MessageScrollerContent aria-busy={status === "streaming"}>   {/* messages */} </MessageScrollerContent>

## A block of code that holds url

- attachment: <AttachmentTrigger   render={     <a       href={url}       target="_blank"       rel="noreferrer"       aria-label="Open workspace.png"     />   } />

## A block of code that html takes dir

- direction: <html dir="rtl">   <body>     <DirectionProvider direction="rtl">       {/* Your app content */}     </DirectionProvider>   </body> </html>

## A block of code that keeps UnaryExpression

- calendar: export function CalendarWithTimezone() {   const [date, setDate] = React.useState<Date | undefined>(undefined)   const [timeZone, setTimeZone] = React.useState<string | undefined>(undefined)    React.useEffect(() => {     setTimeZone(Intl.DateTimeFormat().resolvedOptions().timeZone)   }, [])    return (     <Calendar       mode="single"       selected={date}       onSelect={setDate}       timeZone={timeZone}     />   ) }

## A block of code that keeps nothing known

- carousel: import { type CarouselApi } from "@/components/ui/carousel"  export function Example() {   const [api, setApi] = React.useState<CarouselApi>()   const [current, setCurrent] = React.useState(0)   const [count, setCount] = React.useState(0)    React.useEffect(() => {     if (!api) {       return     }      setCount(api.scrollSnapList().length)     setCurrent(api.selectedScrollSnap() + 1)      api.on("select", () => {       setCurrent(api.selectedScrollSnap() + 1)     })   }, [api])    return (     <Carousel setApi={setApi}>       <CarouselContent>         <CarouselItem>...</CarouselItem>         <CarouselItem>...</CarouselItem>         <CarouselItem>...</CarouselItem>       </CarouselContent>     </Carousel>   ) }
- carousel: import { type CarouselApi } from "@/components/ui/carousel"  export function Example() {   const [api, setApi] = React.useState<CarouselApi>()    React.useEffect(() => {     if (!api) {       return     }      api.on("select", () => {       // Do something on select.     })   }, [api])    return (     <Carousel setApi={setApi}>       <CarouselContent>         <CarouselItem>...</CarouselItem>         <CarouselItem>...</CarouselItem>         <CarouselItem>...</CarouselItem>       </CarouselContent>     </Carousel>   ) }
- trace: const [open, setOpen] = React.useState<boolean>()  <TraceCollapsible   open={open ?? running}   onOpenChange={setOpen} >   <TraceCollapsibleTrigger>     <TraceLine status={running ? "running" : undefined}>…</TraceLine>   </TraceCollapsibleTrigger>   <TraceCollapsibleContent>{text}</TraceCollapsibleContent> </TraceCollapsible>

## A block of code that needs AppSidebar

- sidebar: import { SidebarProvider, SidebarTrigger } from "@/components/ui/sidebar" import { AppSidebar } from "@/components/app-sidebar"  export default function Layout({ children }: { children: React.ReactNode }) {   return (     <SidebarProvider>       <AppSidebar />       <main>         <SidebarTrigger />         {children}       </main>     </SidebarProvider>   ) }

## A block of code that needs Streamdown

- code-block: <Streamdown components={{ code: MarkdownCode }} isAnimating={isStreaming}>   {text} </Streamdown>

## A block of code that reads rows that aren't known

- chart: <Bar dataKey="desktop" fill="var(--color-desktop)" />

## A block of code that returns no element

- chart: const chartData = [   { month: "January", desktop: 186, mobile: 80 },   { month: "February", desktop: 305, mobile: 200 },   { month: "March", desktop: 237, mobile: 120 },   { month: "April", desktop: 73, mobile: 190 },   { month: "May", desktop: 209, mobile: 130 },   { month: "June", desktop: 214, mobile: 140 }, ]
- chart: import { type ChartConfig } from "@/components/ui/chart"  const chartConfig = {   desktop: {     label: "Desktop",     color: "#2563eb",   },   mobile: {     label: "Mobile",     color: "#60a5fa",   }, } satisfies ChartConfig
- chart: const chartConfig = {   desktop: {     label: "Desktop",     color: "var(--chart-1)",   },   mobile: {     label: "Mobile",     color: "var(--chart-2)",   }, } satisfies ChartConfig
- chart: const chartConfig = {   desktop: {     label: "Desktop",     color: "#2563eb",   },   mobile: {     label: "Mobile",     color: "hsl(220, 98%, 61%)",   },   tablet: {     label: "Tablet",     color: "oklch(0.5 0.2 240)",   },   laptop: {     label: "Laptop",     color: "var(--chart-2)",   }, } satisfies ChartConfig
- chart: const chartData = [   { browser: "chrome", visitors: 275, fill: "var(--color-chrome)" },   { browser: "safari", visitors: 200, fill: "var(--color-safari)" }, ]
- chart: const chartData = [   { browser: "chrome", visitors: 187, fill: "var(--color-chrome)" },   { browser: "safari", visitors: 200, fill: "var(--color-safari)" }, ]  const chartConfig = {   visitors: {     label: "Total Visitors",   },   chrome: {     label: "Chrome",     color: "var(--chart-1)",   },   safari: {     label: "Safari",     color: "var(--chart-2)",   }, } satisfies ChartConfig
- chart: const chartData = [   { browser: "chrome", visitors: 187, fill: "var(--color-chrome)" },   { browser: "safari", visitors: 200, fill: "var(--color-safari)" }, ]  const chartConfig = {   chrome: {     label: "Chrome",     color: "var(--chart-1)",   },   safari: {     label: "Safari",     color: "var(--chart-2)",   }, } satisfies ChartConfig
- message-scroller: const MotionMessageScrollerItem = motion.create(MessageScrollerItem)
- message-scroller: const { scrollToMessage, scrollToEnd, scrollToStart } = useMessageScroller()
- message-scroller: const { currentAnchorId, visibleMessageIds } = useMessageScrollerVisibility()
- message-scroller: const { start, end } = useMessageScrollerScrollable()
- questionnaire: const items = [   {     name: "direction",     required: true,     prompt: "What should we prototype next?",     description: "Choose a direction or write your own.",     choices: [       {         value: "delegation",         label: "Delegation",         description: "Show how work moves to a specialist.",       },       {         value: "questions",         label: "Question prompts",         description: "Show choices while the interface waits.",       },       { value: "both", label: "Both together" },     ],     input: { label: "Another answer", placeholder: "Type another answer…" },   },   {     name: "detail",     required: false,     prompt: "How much detail should it include?",     description: "Skip this if you are not sure yet.",     choices: [       { value: "focused", label: "Focused" },       { value: "complete", label: "Complete flow" },     ],   }, ] as const
- sidebar: const SIDEBAR_WIDTH = "16rem" const SIDEBAR_WIDTH_MOBILE = "18rem"
- sidebar: const SIDEBAR_KEYBOARD_SHORTCUT = "b"
- sidebar: import { useSidebar } from "@/components/ui/sidebar"  export function AppSidebar() {   const {     state,     open,     setOpen,     openMobile,     setOpenMobile,     isMobile,     toggleSidebar,   } = useSidebar() }
- toast: toast.add({   title: "Event created",   description: "Sunday, December 3 at 9:00 AM", })
- toast: const id = toast.add({   title: "Event created",   actionProps: {     children: "Undo",     onClick() {       toast.close(id)     },   }, })

## A block of code that shows more than one function

- dark-mode: import { ThemeProvider } from "@/components/theme-provider"  function App() {   return (     <ThemeProvider defaultTheme="dark" storageKey="vite-ui-theme">       {children}     </ThemeProvider>   ) }  export default App
- direction: import { useDirection } from "@/components/ui/direction"  function MyComponent() {   const direction = useDirection()   return <div>Current direction: {direction}</div> }
- message-scroller: import * as React from "react" import { useVirtualizer } from "@tanstack/react-virtual"  function VirtualizedTranscript({   messages, }: {   messages: Array<{ id: string; content: React.ReactNode }> }) {   const viewportRef = React.useRef<HTMLDivElement>(null)    const virtualizer = useVirtualizer({     count: messages.length,     getScrollElement: () => viewportRef.current,     estimateSize: () => 86,     getItemKey: (index) => messages[index]?.id ?? index,     overscan: 8,   })    return (     <MessageScrollerProvider>       <MessageScroller>         <MessageScrollerViewport ref={viewportRef}>           <MessageScrollerContent className="block min-h-full">             <div               className="relative w-full"               style={{ height: virtualizer.getTotalSize() }}             >               {virtualizer.getVirtualItems().map((virtualItem) => {                 const message = messages[virtualItem.index]                  if (!message) {                   return null                 }                  return (                   <div                     key={virtualItem.key}                     ref={virtualizer.measureElement}                     data-index={virtualItem.index}                     className="absolute start-0 top-0 w-full"                     style={{                       transform: `translateY(${virtualItem.start}px)`,                     }}                   >                     <Message>{message.content}</Message>                   </div>                 )               })}             </div>           </MessageScrollerContent>         </MessageScrollerViewport>         <MessageScrollerButton />       </MessageScroller>     </MessageScrollerProvider>   ) }
- questionnaire: function handleSubmit(event: React.FormEvent<HTMLFormElement>) {   event.preventDefault()   const answers = new FormData(event.currentTarget)   // answers.get("direction"), answers.getAll(...) for multiple items. }
- spinner: import { cn } from "cn" import { LoaderIcon } from "lucide-react"  function Spinner({ className, ...props }: React.ComponentProps<"svg">) {   return (     <LoaderIcon       role="status"       aria-label="Loading"       className={cn("size-4 animate-spin", className)}       {...props}     />   ) }  export { Spinner }

## A hook of React's

- direction: The `useDirection` hook is used to get the current direction of the application.
- calendar: The timezone is detected using `Intl.DateTimeFormat().resolvedOptions().timeZone` inside a `useEffect` to ensure compatibility with server-side rendering.
- message-scroller: Use `useMessageScroller` for those controls.
- message-scroller: Use `useMessageScrollerVisibility` to track the reader's position in the conversation.
- message-scroller: Tracking only runs while something subscribes to `useMessageScrollerVisibility`, and rows need a `messageId` to participate.
- message-scroller: Use `useMessageScrollerScrollable` when you need scroll state in JavaScript, such as a status indicator or a custom "jump to latest" control.
- message-scroller: A jump menu or active turn indicator costs nothing until something subscribes to `useMessageScrollerVisibility`.
- sidebar: The `useSidebar` hook is used to control the sidebar.

## A library of React's that reads Markdown

- code-block: Render the message with [Streamdown](https://streamdown.ai) and route fenced code to a `CodeBlock` with `components.code`.
- code-block: Streamdown sets `data-block` on fenced code only, so inline code stays inline.
- code-block: `useIsCodeFenceIncomplete` returns `true` until the closing fence arrives.
- code-block: It only works when Streamdown gets `isAnimating`, so pass `isAnimating` while the message streams.

## A page of shadcn's about React's form libraries or its other sites

- theming: Use [shadcn/create](/create) to preview colors, radius, fonts, and icons, then generate a preset for your project.
- chart: [Browse the Charts Library](/charts).
- collapsible: In a conversation, this is the [File Tree](/docs/ai-elements/base/file-tree) pattern.
- data-table: This is from the [Tasks](/examples/tasks) demo, which shares its features object (and the matching `TasksTableFeatures` type) across every component via a `data-table-features.ts` module — the same pattern we set up in [Set up Table Features](#set-up-table-features).
- marker: A [Checkpoint](/docs/ai-elements/base/checkpoint) is a separator with a button that restores the thread to that point.
- sidebar: [Browse the Blocks Library](/blocks).
- table: You can also see an example of a data table in the [Tasks](/examples/tasks) demo.
- trace: See [AI Elements](/docs/ai-elements) for examples and code.
- trace: [Chain of Thought](/docs/ai-elements/base/chain-of-thought)
- trace: [Plan](/docs/ai-elements/base/plan)
- trace: [Queue](/docs/ai-elements/base/queue)
- trace: [Reasoning](/docs/ai-elements/base/reasoning)
- trace: [Sources](/docs/ai-elements/base/sources)
- trace: [Stack Trace](/docs/ai-elements/base/stack-trace)
- trace: [Subagent](/docs/ai-elements/base/subagent)
- trace: [Task](/docs/ai-elements/base/task)
- trace: [Terminal](/docs/ai-elements/base/terminal)
- trace: [Test Results](/docs/ai-elements/base/test-results)
- trace: [Tool](/docs/ai-elements/base/tool)
- trace: See [Sources](/docs/ai-elements/base/sources) for more examples.
- trace: See [Chain of Thought](/docs/ai-elements/base/chain-of-thought) and [Task](/docs/ai-elements/base/task) for more examples.
- trace: See [Reasoning](/docs/ai-elements/base/reasoning) for more examples.
- trace: Render tool parts from the AI SDK. Map the tool part as in [Tool](/docs/ai-elements/base/tool#states).
- trace: See [Tool](/docs/ai-elements/base/tool) for more examples.

## A picture of shadcn's site

- sidebar: Sidebar Structure
- sidebar: Sidebar Menu

## A prop no step of Rask's stands for

- attachment: For a row of presentational attachments, make the group itself focusable and scrollable by adding `tabIndex={0}`, `role="group"`, and an `aria-label`.
- bubble: You can use the `role` prop on the `Message` component to automatically align the bubble to the start or end of the conversation.
- button-group: Control the size of buttons using the `size` prop on individual buttons.
- calendar: Use the `mode="range"` prop to enable range selection.
- carousel: You can pass options to the carousel using the `opts` prop.
- carousel: Use a state and the `setApi` prop to get an instance of the carousel API.
- carousel: You can use the `plugins` prop to add plugins to the carousel.
- chart: Use the `dataKey` prop to map your data to the chart.
- chart: You can turn on the `accessibilityLayer` prop to add an accessible layer to your chart.
- code-block: `CodeBlockContent` has `tabIndex={0}`, so keyboard users can focus it and scroll it.
- code-block: Pass `tabIndex={-1}` to remove the tab stop.
- combobox: Use the `autoHighlight` prop to automatically highlight the first item on filter.
- message-scroller: It uses `role="region"`, `aria-label="Messages"`, and `tabIndex={0}`, so keyboard users can focus the transcript and scroll it directly.
- message-scroller: When there is nothing to scroll toward, it sets `inert`, uses `tabIndex={-1}`, and exposes `data-active="false"` so inactive scroll controls do not create extra focus stops.

## A question whose answer is about React

- calendar: **Why client-side?**

## A sentence about one that is left out

- theming: Want to build your theme visually?
- theming: This is the default.
- direction: This is essential for supporting right-to-left languages like Arabic, Hebrew, and Persian.
- code-block: Use it to disable the copy button while the code is incomplete.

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
- attachment: | Prop          | Type                                                         | Default        | Description                                       |
- attachment: | Prop        | Type                | Default  | Description                                    |
- attachment: | Prop        | Type     | Default | Description                                      |
- attachment: | Prop        | Type     | Default | Description                               |
- attachment: | Prop        | Type     | Default | Description                                     |
- attachment: | Prop        | Type     | Default | Description                                 |
- attachment: | Prop       | Type                                  | Default     | Description                              |
- attachment: | Prop       | Type                             | Default | Description                                    |
- attachment: | Prop        | Type     | Default | Description                               |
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
- bubble: | Prop        | Type     | Default | Description                                    |
- bubble: | Prop        | Type                                                                                       | Default     | Description                                      |
- bubble: | Prop        | Type                       | Default | Description                                               |
- bubble: | Prop        | Type                | Default    | Description                                      |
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
- chart: | Prop            | Type                     | Description                                  |
- code-block: | Prop        | Type                         | Default     | Description                                                     |
- code-block: | Prop        | Type     | Default | Description                                |
- code-block: | Prop        | Type     | Default | Description                               |
- code-block: | Prop        | Type     | Default | Description                                 |
- code-block: | Prop        | Type     | Default | Description                                |
- code-block: | Prop          | Type              | Default | Description                                                     |
- code-block: | Prop        | Type                                                 | Default     | Description                              |
- code-block: | Prop        | Type     | Default | Description                                |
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
- marker: | Prop        | Type                                   | Default     | Description                                      |
- marker: | Prop        | Type     | Default | Description                                   |
- marker: | Prop        | Type     | Default | Description                                      |
- message: | Prop        | Type     | Default | Description                                    |
- message: | Prop        | Type               | Default   | Description                                       |
- message: | Prop        | Type     | Default | Description                                     |
- message: | Prop        | Type     | Default | Description                                      |
- message: | Prop        | Type     | Default | Description                                |
- message: | Prop        | Type     | Default | Description                                |
- native-select: | Prop       | Type      | Default |
- native-select: | Prop       | Type      | Default |
- sidebar: | Name           | Type                      | Description                                  |
- sidebar: | Property      | Type                              | Description                       |
- sidebar: | Prop        | Description                                                  |
- sidebar: | Property        | Type                      | Description                                   |
- trace: | Prop        | Type     | Default | Description                              |
- trace: | Prop        | Type                                | Default | Description                              |
- trace: | Prop        | Type     | Default | Description                                   |
- trace: | Prop        | Type     | Default | Description                               |
- trace: | Prop        | Type     | Default | Description                                     |
- trace: | Prop           | Type                      | Default | Description                                             |
- trace: | Prop        | Type     | Default | Description                                 |
- trace: | Prop          | Type      | Default | Description                                                                 |

## An element of React's, alone

- data-table: `<DataTable columns={columns} data={data} />`

## Code to copy: Rask's parts come in a package

- chart: Copy and paste into your apps.
- chart: A collection of chart components that you can copy and paste into your apps.

## Drawing one element as another: in Rask an address makes a link, and a trigger holds its button

- attachment: `AttachmentAction` renders a `Button`, and `AttachmentTrigger` renders a real `<button>` (or your element via `render`).
- badge: Use the `render` prop to render a link as a badge.
- breadcrumb: To use a custom link component from your routing library, you can use the `render` prop on `<BreadcrumbLink />`.
- bubble: Polymorphic content via `render` for link and button bubbles
- bubble: You can turn a bubble into a link or button by using the `render` prop on `BubbleContent`.
- bubble: When a bubble is clickable, render it as a real `<button>` or `<a>` with the `render` prop so it is focusable and exposes the correct role.
- button: You can use the `buttonVariants` helper to make a link look like a button.
- button: **Do not use `<Button render={<a />} nativeButton={false} />` for links.**
- button: Use `buttonVariants` with a plain `<a>` tag instead.
- button-group: Use the `render` prop to render a custom component as the text, for example a label.
- combobox: You can trigger the combobox from a button or any other component by using the `render` prop.
- item: Use the `render` prop to render the item as a link.
- marker: Polymorphic root via `render` for link and button markers
- marker: Turn a marker into a link or button with the `render` prop on `Marker`.
- marker: The bottom border is decorative, so choose `role="status"`, `render`, or no role based on the marker's purpose.
- marker: When a marker links or triggers an action, render it as a real `<button>` or `<a>` with the `render` prop so it is focusable and exposes the correct role.
- navigation-menu: Use the `render` prop to compose a custom link component such as Next.js `Link`.
- sidebar: By default, the `SidebarMenuButton` renders a button but you can use the `render` prop to render a different component such as a `Link` or an `a` tag.

## How React draws a page again

- message-scroller: Our performance goal for `MessageScroller` is to keep the scroll hot path outside of React state: no React rerenders for transcript rows, no forced layout on every scroll, and as little off-screen paint work as the browser can avoid.

## How TanStack Table is written

- data-table: [Set up Table Features](#set-up-table-features)
- data-table: **`<table.FlexRender />` vs `flexRender`:** This guide uses v9's `<table.FlexRender header={header} />` and `<table.FlexRender cell={cell} />` component, available right on the table instance — no extra import needed.
- data-table: The classic `flexRender(component, context)` helper from v8 still works too, if you prefer the function form (or need to render outside the component that owns `table`, where you can also import the standalone `<FlexRender />`).
- data-table: Update the `header` and `cell` definitions for amount as follows:
- data-table: Update our columns definition to add a new `actions` column.
- data-table: The `actions` cell returns a `<DropdownMenu />` component.
- data-table: You can access the row data using `row.original` in the `cell` function.
- data-table: We can add pagination controls to our table using the `<Button />` component and the `table.previousPage()`, `table.nextPage()` API methods.
- data-table: The `rowSortingFeature` and sorted row model are already registered in our features object, so all that's left is wiring up the sorting state.
- data-table: The `columnFilteringFeature` and filtered row model are already part of our features object, so we only need to wire up the filter state and render an input.
- data-table: You can show the number of selected rows using the `table.getFilteredSelectedRowModel()` API.

## Props handed on to Base UI

- attachment: Renders a [`Button`](/docs/components/button) and accepts all of its props.
- avatar: It accepts all Base UI Avatar Image props.
- avatar: It accepts all Base UI Avatar Fallback props.
- button: The Base UI `Button` component always applies `role="button"`, which overrides the semantic link role on `<a>` elements.
- code-block: It accepts the props of [`Button`](/docs/components/base/button).
- drawer: `DrawerContent` composes the portal, overlay, viewport, and popup from Base UI. For lower-level control, `DrawerPortal`, `DrawerOverlay`, and `DrawerSwipeHandle` are also exported.
- input-group: All other props are passed through to the underlying `<Input />` component.
- input-group: All other props are passed through to the underlying `<Textarea />` component.
- trace: It accepts the props of [`Collapsible`](/docs/components/base/collapsible).

## Recharts, the library of React's under shadcn's charts, and its versions: in Rask the parts of its names are Rask's own

- chart: Built using Recharts.
- chart: **Updated:** The `chart` component now uses Recharts v3.
- chart: If you're upgrading existing chart code, see [Updating to Recharts v3](#updating-to-recharts-v3).
- chart: We use [Recharts](https://recharts.org/) under the hood.
- chart: We do not wrap Recharts.
- chart: This means you're not locked into an abstraction.
- chart: When a new Recharts version is released, you can follow the official upgrade path to upgrade your charts.
- chart: **The components are yours**.

## Shadcn's part without its look, a package for React

- message-scroller: The behavior in `MessageScroller` comes from the `@shadcn/react` package.
- message-scroller: To use it directly with your own markup and styles, see [Message Scroller](/docs/react/message-scroller) under @shadcn/react.
- questionnaire: See the [headless Questionnaire](/docs/react/questionnaire) for the complete behavior.
- questionnaire: See the [Questionnaire accessibility guide](/docs/react/questionnaire#accessibility) for labeling custom compositions and the complete keyboard behavior.
- questionnaire: The behavior in `Questionnaire` comes from the `@shadcn/react` package.
- questionnaire: To use it directly with your own markup and styles, see [Questionnaire](/docs/react/questionnaire) under @shadcn/react.

## State kept in a pair of props: in Rask a member is bound

- checkbox: Use `defaultChecked` for uncontrolled checkboxes, or `checked` and `onCheckedChange` to control the state.
- collapsible: Use the `open` and `onOpenChange` props to control the state.
- field: See the [Form](/docs/forms) documentation for building forms with the `Field` component and [React Hook Form](/docs/forms/react-hook-form), [Tanstack Form](/docs/forms/tanstack-form), or [Formisch](/docs/forms/formisch).
- field: Accessible error container that accepts children or an `errors` array (e.g., from `react-hook-form`).
- field: When the `errors` array contains multiple messages, the component renders a list automatically.
- input-otp: Use the `value` and `onChange` props to control the input value.
- sidebar: Use the `open` and `onOpenChange` props to control the sidebar.
- trace: Use `defaultOpen` on `TraceCollapsible` to start open, or `open` with `onOpenChange` to control a row.

## The documentation of the library under shadcn's component

- aspect-ratio: For more information, see the [Base UI documentation](https://base-ui.com/react/components/aspect-ratio#api-reference).
- avatar: For more information about Base UI Avatar props, see the [Base UI documentation](https://base-ui.com/react/components/avatar#api-reference).
- calendar: See the [React DayPicker](https://react-day-picker.js.org) documentation for more information.
- calendar: The `Calendar` component is built on top of [React DayPicker](https://react-day-picker.js.org).
- command: The `<Command />` component uses the [`cmdk`](https://github.com/dip/cmdk) component by [Dip](https://www.dip.org/).
- data-table: If we do that, we'll lose the flexibility that [headless UI](https://tanstack.com/table/latest/docs/overview#what-is-headless-ui) provides.
- data-table: This guide will show you how to use [TanStack Table](https://tanstack.com/table) and the `<Table />` component to build your own custom data table.
- data-table: See the [filtering docs](https://tanstack.com/table/latest/docs/framework/react/guide/column-filtering) for more information on customizing filters.
- data-table: Adding column visibility is fairly simple using `@tanstack/react-table` visibility API.
- date-picker: See the [React DayPicker](https://react-day-picker.js.org) documentation for more information.
- date-picker: This component uses the `chrono-node` library to parse natural language dates.
- drawer: The drawer component now uses [Base UI](https://base-ui.com/react/components/drawer) instead of Vaul.
- input-otp: Input OTP is built on top of [input-otp](https://github.com/guilhermerodz/input-otp) by [@guilherme_rodz](https://twitter.com/guilherme_rodz).
- resizable: The `Resizable` component is built on top of [react-resizable-panels](https://github.com/bvaughn/react-resizable-panels) by [bvaughn](https://github.com/bvaughn).
- table: Combine it with [@tanstack/react-table](https://tanstack.com/table/latest) to create tables with sorting, filtering and pagination.

## The file shadcn's CLI copies into an app: Rask's parts come in a package

- theming: To use CSS variables for theming, set `tailwind.cssVariables` to `true` in your `components.json` file.
- code-block: Edit the list in `lib/highlighter.tsx`.
- data-table: **Tip**: If you find yourself using `<DataTable />` in multiple places, this is the component you could make reusable by extracting it to `components/ui/data-table.tsx`.
- sidebar: If you have a single sidebar in your application, you can use the `SIDEBAR_WIDTH` and `SIDEBAR_WIDTH_MOBILE` variables in `sidebar.tsx` to set the width of the sidebar.
- trace: Write it as a sentence that says what happened, like "Edited trace.tsx", not just "trace.tsx".

## The library that colours shadcn's code: what does it in C# is shown under the same heading

- code-block: **It highlights without WASM.** `useHighlightedCode` uses Shiki's JavaScript engine, loads each language on first use and renders ANSI colors in terminal output.
- code-block: On the server, `highlightCode` keeps Shiki out of the client bundle.
- code-block: `useHighlightedCode` highlights with [Shiki](https://shiki.style) and returns one React node per line for `CodeBlockLine`.
- code-block: Shiki uses its JavaScript regex engine, so there is no WASM to load.
- code-block: Each language loads the first time it is used.
- code-block: The list ships with `bash`, `css`, `diff`, `html`, `javascript`, `json`, `jsx`, `markdown`, `python`, `sql`, `tsx`, `typescript` and `yaml`, plus aliases such as `ts`, `js`, `sh` and `yml`.
- code-block: `highlightCode` is async and works in a Server Component, so Shiki stays out of the client bundle.
- code-block: While the code streams, the hook tokenizes only the new lines, starting where the last line left off.
- code-block: Lines that did not change keep the same nodes, so React skips them.

## The settings of shadcn's CLI

- theming: {   "style": "base-nova",   "rsc": true,   "tailwind": {     "config": "",     "css": "app/globals.css",     "baseColor": "neutral",     "cssVariables": true   } }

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
- message-scroller: It only works for `"end"`, and only when the messages are already in the HTML. Add `suppressHydrationWarning` on the viewport.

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
- questionnaire: Descriptions and active errors are associated with the current item, and invalid items and answer controls expose `aria-invalid`.
- radio-group: Use `aria-invalid` on `RadioGroupItem` and `data-invalid` on `Field` to show validation errors.
- select: Add the `data-invalid` attribute to the `Field` component and the `aria-invalid` attribute to the `SelectTrigger` component to show an error state.
- switch: Add the `data-disabled` prop to the `Field` component for styling.
- switch: Add the `aria-invalid` prop to the `Switch` component to indicate an invalid state.
- switch: Add the `data-invalid` prop to the `Field` component for styling.
- textarea: To style the disabled state, add the `data-disabled` attribute to the `Field` component.
- textarea: Use the `aria-invalid` prop to mark the textarea as invalid.
- textarea: To style the invalid state, add the `data-invalid` attribute to the `Field` component.

## What a file of React's asks for first: a part of Rask's is there

- chart: Import the `CartesianGrid` component.
- chart: Import the `XAxis` component.
- chart: Import the `ChartTooltip` and `ChartTooltipContent` components.
- chart: Import the `ChartLegend` and `ChartLegendContent` components.

## What a toast is, said in an object: in Rask it is the method that says it, Toast.Success, and the steps after it

- toast: Set the `type` option to render a status icon.
- toast: The built-in renderer recognizes `success`, `info`, `warning`, `error`, and `loading`.
- toast: Pass button props with `actionProps` to render an action.
