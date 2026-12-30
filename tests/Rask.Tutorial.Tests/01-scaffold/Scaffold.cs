/*
<page title="Ch 1 · Scaffold" group="Tutorial" order="2"
      description="Create an ASP.NET Core app with a database, accounts, jobs, mail and an operator page in one command, run it, and see what is where."
      search="Tutorial: scaffold an ASP.NET Core app and run it" files="Scaffold" />

One command writes the app, and it runs at once.

```bash
curl -sSL https://rask.sh/rask.sh | sh
rask new Shop
cd Shop
rask dev
```

Open the address it prints. Leave `rask dev` running for the rest of the tutorial: what you save shows in the open page.

## What is there already

| Open | What it is |
|---|---|
| `/` | the first page, `Features/Home/HomePage.cs` |
| `/register`, `/login` | accounts |
| `/devices` | where you are signed in; it sends a visitor to `/login` |
| `/_rask` | the operator's page, for the administrator |

Register now: the first account is the administrator. The form asks for a token that nobody else can know: `rask dev` printed it in the
terminal, in the line "This Rask app has no accounts yet".

The pages under `Features/Auth` are yours to change. The database is the file `app.db`; its tables came with the first migration, in
`Migrations/`.

## How the app is laid out

`Program.cs` is one line, `RaskApp.Create(args).Run<App>()`. Everything is on: the database, accounts, jobs, mail, cache, events, files,
push and backups. What needs something of yours, such as a mail server, waits until `appsettings.json` names it.

Everything you add goes into a folder of `Features` named for what it is about. A chapter's tests go into the same folder of `Shop.Tests`:

```text
Shop/
  Features/Products/Product.cs
  Features/Orders/Order.cs
  Shop.Tests/Features/Products/ProductTests.cs
```

[`rask new`](https://rask.sh/docs/guides/rask-new/) has every file and every option.

## The common mistake

Looking for the place to register a page, a service, a table or a handler. There is none: the build finds what you declare.

Next: [the first feature](https://rask.sh/docs/guides/02-first-feature/).
*/
