<!-- Written by scripts/docs/readme.cs from the package's description. Edit that, not this file. -->
# Rask.Outbox

A transactional outbox for .NET on your app's own database (no broker, no Redis): give a domain-event handler `IDurableHandler<T>` and its row is written to an `OutboxMessage` table in the **same transaction** as the change that raised the event, so it is never lost and never fires for a rolled-back change. A background `OutboxProcessor` then runs each handler at-least-once with retries, woken by the save itself. Plain `IEventHandler<T>`s keep running in memory; each handler chooses. Server-side; pairs with Rask.Data.

## Install

```sh
dotnet add package Rask.Outbox
```

The documentation: https://rask.sh/docs/
