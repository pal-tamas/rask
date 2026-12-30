# Typography

Styles for headings, paragraphs, lists, etc.

We do not ship any typography styles by default. This page is an example of how you can use utility classes to style your text.

<!-- example:typography-demo -->

```csharp
Div[
    H1.Class("scroll-m-20 text-4xl font-extrabold tracking-tight text-balance")["Taxing Laughter: The Joke Tax Chronicles"],
    P.Class("text-xl leading-7 text-muted-foreground [&:not(:first-child)]:mt-6")[
        "Once upon a time, in a far-off land, there was a very lazy king who spent all day lounging on his throne. One day, his advisors came to him with a problem: the kingdom was running out of money."
    ],
    H2.Class("mt-10 scroll-m-20 border-b pb-2 text-3xl font-semibold tracking-tight transition-colors first:mt-0")[
        "The King's Plan"
    ],
    P.Class("leading-7 [&:not(:first-child)]:mt-6")[
        "The king thought long and hard, and finally came up with ",
        A.Href("#").Class("font-medium text-primary underline underline-offset-4")["a brilliant plan"],
        ": he would tax the jokes in the kingdom."
    ],
    Blockquote.Class("mt-6 border-l-2 pl-6 italic")[
        "\"After all,\" he said, \"everyone enjoys a good joke, so it's only fair that they should pay for the privilege.\""
    ],
    H3.Class("mt-8 scroll-m-20 text-2xl font-semibold tracking-tight")["The Joke Tax"],
    P.Class("leading-7 [&:not(:first-child)]:mt-6")[
        "The king's subjects were not amused. They grumbled and complained, but the king was firm:"
    ],
    Ul.Class("my-6 ml-6 list-disc [&>li]:mt-2")[
        Li["1st level of puns: 5 gold coins"],
        Li["2nd level of jokes: 10 gold coins"],
        Li["3rd level of one-liners : 20 gold coins"]
    ],
    P.Class("leading-7 [&:not(:first-child)]:mt-6")[
        "As a result, people stopped telling jokes, and the kingdom fell into a gloom. But there was one person who refused to let the king's foolishness get him down: a court jester named Jokester."
    ],
    H3.Class("mt-8 scroll-m-20 text-2xl font-semibold tracking-tight")["Jokester's Revolt"],
    P.Class("leading-7 [&:not(:first-child)]:mt-6")[
        "Jokester began sneaking into the castle in the middle of the night and leaving jokes all over the place: under the king's pillow, in his soup, even in the royal toilet. The king was furious, but he couldn't seem to stop Jokester."
    ],
    P.Class("leading-7 [&:not(:first-child)]:mt-6")[
        "And then, one day, the people of the kingdom discovered that the jokes left by Jokester were so funny that they couldn't help but laugh. And once they started laughing, they couldn't stop."
    ],
    H3.Class("mt-8 scroll-m-20 text-2xl font-semibold tracking-tight")["The People's Rebellion"],
    P.Class("leading-7 [&:not(:first-child)]:mt-6")[
        "The people of the kingdom, feeling uplifted by the laughter, started to tell jokes and puns again, and soon the entire kingdom was in on the joke."
    ],
    Div.Class("my-6 w-full overflow-y-auto")[
        Table.Class("w-full")[
            Thead[
                Tr.Class("m-0 border-t p-0 even:bg-muted")[
                    Th.Class("border px-4 py-2 text-left font-bold [&[align=center]]:text-center [&[align=right]]:text-right")[
                        "King's Treasury"
                    ],
                    Th.Class("border px-4 py-2 text-left font-bold [&[align=center]]:text-center [&[align=right]]:text-right")[
                        "People's happiness"
                    ]
                ]
            ],
            Tbody[
                Tr.Class("m-0 border-t p-0 even:bg-muted")[
                    Td.Class("border px-4 py-2 text-left [&[align=center]]:text-center [&[align=right]]:text-right")["Empty"],
                    Td.Class("border px-4 py-2 text-left [&[align=center]]:text-center [&[align=right]]:text-right")["Overflowing"]
                ],
                Tr.Class("m-0 border-t p-0 even:bg-muted")[
                    Td.Class("border px-4 py-2 text-left [&[align=center]]:text-center [&[align=right]]:text-right")["Modest"],
                    Td.Class("border px-4 py-2 text-left [&[align=center]]:text-center [&[align=right]]:text-right")["Satisfied"]
                ],
                Tr.Class("m-0 border-t p-0 even:bg-muted")[
                    Td.Class("border px-4 py-2 text-left [&[align=center]]:text-center [&[align=right]]:text-right")["Full"],
                    Td.Class("border px-4 py-2 text-left [&[align=center]]:text-center [&[align=right]]:text-right")["Ecstatic"]
                ]
            ]
        ]
    ],
    P.Class("leading-7 [&:not(:first-child)]:mt-6")[
        "The king, seeing how much happier his subjects were, realized the error of his ways and repealed the joke tax. Jokester was declared a hero, and the kingdom lived happily ever after."
    ],
    P.Class("leading-7 [&:not(:first-child)]:mt-6")[
        "The moral of the story is: never underestimate the power of a good laugh and always be careful of bad ideas."
    ]
]
```

## h1

<!-- example:typography-h1 -->

```csharp
H1.Class("scroll-m-20 text-center text-4xl font-extrabold tracking-tight text-balance")["Taxing Laughter: The Joke Tax Chronicles"]
```

## h2

<!-- example:typography-h2 -->

```csharp
H2.Class("scroll-m-20 border-b pb-2 text-3xl font-semibold tracking-tight first:mt-0")["The People of the Kingdom"]
```

## h3

<!-- example:typography-h3 -->

```csharp
H3.Class("scroll-m-20 text-2xl font-semibold tracking-tight")["The Joke Tax"]
```

## h4

<!-- example:typography-h4 -->

```csharp
H4.Class("scroll-m-20 text-xl font-semibold tracking-tight")["People stopped telling jokes"]
```

## p

<!-- example:typography-p -->

```csharp
P.Class("leading-7 [&:not(:first-child)]:mt-6")[
    "The king, seeing how much happier his subjects were, realized the error of his ways and repealed the joke tax."
]
```

## blockquote

<!-- example:typography-blockquote -->

```csharp
Blockquote.Class("mt-6 border-l-2 pl-6 italic")[
    "\"After all,\" he said, \"everyone enjoys a good joke, so it's only fair that they should pay for the privilege.\""
]
```

## table

<!-- example:typography-table -->

```csharp
Div.Class("my-6 w-full overflow-y-auto")[
    Table.Class("w-full")[
        Thead[
            Tr.Class("m-0 border-t p-0 even:bg-muted")[
                Th.Class("border px-4 py-2 text-left font-bold [&[align=center]]:text-center [&[align=right]]:text-right")[
                    "King's Treasury"
                ],
                Th.Class("border px-4 py-2 text-left font-bold [&[align=center]]:text-center [&[align=right]]:text-right")[
                    "People's happiness"
                ]
            ]
        ],
        Tbody[
            Tr.Class("m-0 border-t p-0 even:bg-muted")[
                Td.Class("border px-4 py-2 text-left [&[align=center]]:text-center [&[align=right]]:text-right")["Empty"],
                Td.Class("border px-4 py-2 text-left [&[align=center]]:text-center [&[align=right]]:text-right")["Overflowing"]
            ],
            Tr.Class("m-0 border-t p-0 even:bg-muted")[
                Td.Class("border px-4 py-2 text-left [&[align=center]]:text-center [&[align=right]]:text-right")["Modest"],
                Td.Class("border px-4 py-2 text-left [&[align=center]]:text-center [&[align=right]]:text-right")["Satisfied"]
            ],
            Tr.Class("m-0 border-t p-0 even:bg-muted")[
                Td.Class("border px-4 py-2 text-left [&[align=center]]:text-center [&[align=right]]:text-right")["Full"],
                Td.Class("border px-4 py-2 text-left [&[align=center]]:text-center [&[align=right]]:text-right")["Ecstatic"]
            ]
        ]
    ]
]
```

## list

<!-- example:typography-list -->

```csharp
Ul.Class("my-6 ml-6 list-disc [&>li]:mt-2")[
    Li["1st level of puns: 5 gold coins"],
    Li["2nd level of jokes: 10 gold coins"],
    Li["3rd level of one-liners : 20 gold coins"]
]
```

## Inline code

<!-- example:typography-inline-code -->

```csharp
Code.Class("relative rounded bg-muted px-[0.3rem] py-[0.2rem] font-mono text-sm font-semibold")["@radix-ui/react-alert-dialog"]
```

## Lead

<!-- example:typography-lead -->

```csharp
P.Class("text-xl text-muted-foreground")["A modal dialog that interrupts the user with important content and expects a response."]
```

## Large

<!-- example:typography-large -->

```csharp
Div.Class("text-lg font-semibold")["Are you absolutely sure?"]
```

## Small

<!-- example:typography-small -->

```csharp
Small.Class("text-sm leading-none font-medium")["Email address"]
```

## Muted

<!-- example:typography-muted -->

```csharp
P.Class("text-sm text-muted-foreground")["Enter your email address."]
```
