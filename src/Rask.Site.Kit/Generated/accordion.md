# Accordion

A vertically stacked set of interactive headings that each reveal a section of content.

<!-- example:accordion-demo *:data-[slot=accordion]:max-w-sm min-h-[300px] -->

```csharp
Ui.Accordion.Value("shipping").Class("max-w-lg")[
    Ui.AccordionItem.Value("shipping")[
        Ui.AccordionTrigger["What are your shipping options?"],
        Ui.AccordionContent[
            "We offer standard (5-7 days), express (2-3 days), and overnight shipping. Free shipping on international orders."
        ]
    ],
    Ui.AccordionItem.Value("returns")[
        Ui.AccordionTrigger["What is your return policy?"],
        Ui.AccordionContent[
            "Returns accepted within 30 days. Items must be unused and in original packaging. Refunds processed within 5-7 business days."
        ]
    ],
    Ui.AccordionItem.Value("support")[
        Ui.AccordionTrigger["How can I contact customer support?"],
        Ui.AccordionContent["Reach us via email, live chat, or phone. We respond within 24 hours during business days."]
    ]
]
```

## Usage

```csharp
Ui.Accordion.Value("item-1")[
    Ui.AccordionItem.Value("item-1")[
        Ui.AccordionTrigger["Is it accessible?"],
        Ui.AccordionContent["Yes. It adheres to the WAI-ARIA design pattern."]
    ]
]
```

Its items are the browser's own `<details>`: they open without a round trip and before the page is live, and find-in-page opens the one that holds the words.

## Composition

Use the following composition to build an `Accordion`:

```text
Accordion
├── AccordionItem
│   ├── AccordionTrigger
│   └── AccordionContent
└── AccordionItem
    ├── AccordionTrigger
    └── AccordionContent
```

## Basic

A basic accordion that shows one item at a time. The first item is open by default.

<!-- example:accordion-basic *:data-[slot=accordion]:max-w-sm min-h-[300px] -->

```csharp
var items = new[]
{
    new { Value = "item-1", Trigger = "How do I reset my password?", Content = "Click on 'Forgot Password' on the login page, enter your email address, and we'll send you a link to reset your password. The link will expire in 24 hours." },
    new { Value = "item-2", Trigger = "Can I change my subscription plan?", Content = "Yes, you can upgrade or downgrade your plan at any time from your account settings. Changes will be reflected in your next billing cycle." },
    new { Value = "item-3", Trigger = "What payment methods do you accept?", Content = "We accept all major credit cards, PayPal, and bank transfers. All payments are processed securely through our payment partners." },
};

return Ui.Accordion.Value("item-1").Class("max-w-lg")[
    items.Select(item => Ui.AccordionItem.Key(item.Value).Value(item.Value)[
        Ui.AccordionTrigger[item.Trigger],
        Ui.AccordionContent[item.Content]
    ])
];
```

## Multiple

Use `.Multiple` to allow multiple items to be open at the same time.

<!-- example:accordion-multiple *:data-[slot=accordion]:max-w-sm min-h-[450px] -->

```csharp
var items = new[]
{
    new { Value = "notifications", Trigger = "Notification Settings", Content = "Manage how you receive notifications. You can enable email alerts for updates or push notifications for mobile devices." },
    new { Value = "privacy", Trigger = "Privacy & Security", Content = "Control your privacy settings and security preferences. Enable two-factor authentication, manage connected devices, review active sessions, and configure data sharing preferences. You can also download your data or delete your account." },
    new { Value = "billing", Trigger = "Billing & Subscription", Content = "View your current plan, payment history, and upcoming invoices. Update your payment method, change your subscription tier, or cancel your subscription." },
};

return Ui.Accordion.Value("notifications").Multiple().Class("max-w-lg")[
    items.Select(item => Ui.AccordionItem.Key(item.Value).Value(item.Value)[
        Ui.AccordionTrigger[item.Trigger],
        Ui.AccordionContent[item.Content]
    ])
];
```

## Disabled

Use `.Disabled` on `AccordionItem` to disable individual items.

<!-- example:accordion-disabled *:data-[slot=accordion]:max-w-sm min-h-[300px] -->

```csharp
Ui.Accordion.Class("w-full")[
    Ui.AccordionItem.Value("item-1")[
        Ui.AccordionTrigger["Can I access my account history?"],
        Ui.AccordionContent[
            "Yes, you can view your complete account history including all transactions, plan changes, and support tickets in the Account History section of your dashboard."
        ]
    ],
    Ui.AccordionItem.Value("item-2").Disabled()[
        Ui.AccordionTrigger["Premium feature information"],
        Ui.AccordionContent["This section contains information about premium features. Upgrade your plan to access this content."]
    ],
    Ui.AccordionItem.Value("item-3")[
        Ui.AccordionTrigger["How do I update my email address?"],
        Ui.AccordionContent[
            "You can update your email address in your account settings. You'll receive a verification email at your new address to confirm the change."
        ]
    ]
]
```

## Borders

Add `border` to the `Accordion` and `border-b last:border-b-0` to the `AccordionItem` to add borders to the items.

<!-- example:accordion-borders *:data-[slot=accordion]:max-w-sm min-h-[300px] -->

```csharp
var items = new[]
{
    new { Value = "billing", Trigger = "How does billing work?", Content = "We offer monthly and annual subscription plans. Billing is charged at the beginning of each cycle, and you can cancel anytime. All plans include automatic backups, 24/7 support, and unlimited team members." },
    new { Value = "security", Trigger = "Is my data secure?", Content = "Yes. We use end-to-end encryption, SOC 2 Type II compliance, and regular third-party security audits. All data is encrypted at rest and in transit using industry-standard protocols." },
    new { Value = "integration", Trigger = "What integrations do you support?", Content = "We integrate with 500+ popular tools including Slack, Zapier, Salesforce, HubSpot, and more. You can also build custom integrations using our REST API and webhooks." },
};

return Ui.Accordion.Value("billing").Class("max-w-lg rounded-lg border")[
    items.Select(item => Ui.AccordionItem.Key(item.Value).Value(item.Value).Class("border-b px-4 last:border-b-0")[
        Ui.AccordionTrigger[item.Trigger],
        Ui.AccordionContent[item.Content]
    ])
];
```

## Card

Wrap the `Accordion` in a `Card` component.

<!-- example:accordion-card *:data-[slot=accordion]:max-w-sm min-h-[435px] -->

```csharp
var items = new[]
{
    new { Value = "plans", Trigger = "What subscription plans do you offer?", Content = "We offer three subscription tiers: Starter ($9/month), Professional ($29/month), and Enterprise ($99/month). Each plan includes increasing storage limits, API access, priority support, and team collaboration features." },
    new { Value = "billing", Trigger = "How does billing work?", Content = "Billing occurs automatically at the start of each billing cycle. We accept all major credit cards, PayPal, and ACH transfers for enterprise customers. You'll receive an invoice via email after each payment." },
    new { Value = "cancel", Trigger = "How do I cancel my subscription?", Content = "You can cancel your subscription anytime from your account settings. There are no cancellation fees or penalties. Your access will continue until the end of your current billing period." },
};

return Ui.Card.Class("w-full max-w-sm")[
    Ui.CardHeader[
        Ui.CardTitle["Subscription & Billing"],
        Ui.CardDescription["Common questions about your account, plans, payments and cancellations."]
    ],
    Ui.CardContent[
        Ui.Accordion.Value("plans")[
            items.Select(item => Ui.AccordionItem.Key(item.Value).Value(item.Value)[
                Ui.AccordionTrigger[item.Trigger],
                Ui.AccordionContent[item.Content]
            ])
        ]
    ]
];
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Accordion

shadcn's `Accordion`: headings that open what stands under them, one at a time unless `Multiple`.

| Step | Takes | |
|---|---|---|
| `.Multiple` | `bool` | Whether several may be open at a time. |
| `.Value` | `string[]` | The items open at first, by their `Value`. |

### AccordionItem

shadcn's `AccordionItem`: a heading and what it opens.

| Step | Takes | |
|---|---|---|
| `.Value` | `string` | What the accordion calls it. |
| `.Disabled` | `bool` | Whether it can't be opened or closed. |

### AccordionTrigger

shadcn's `AccordionTrigger`: the heading that opens its item.

### AccordionContent

shadcn's `AccordionContent`: what the heading opens. `Class` is for the box inside, as in shadcn's.
