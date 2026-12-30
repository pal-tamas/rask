# Testing gaps

Where Rask's own tests are thin, and what would close it. **A behaviour is proven once, at the lowest layer that can prove
it**: a unit test in memory; an integration test on a real SQLite or provider database, a `TestServer` host or a generator
driver; E2E in a browser or a real process. No test for a getter, for what a generator test already proves, for what EF Core
or ASP.NET Core do on their own, or to move a percentage.

## The thinnest packages

Line and branch coverage of the unit shards; `scripts/coverage-baseline.json` holds the floor of every package.

| Package | Line % | Branch % | Lines |
|---|---:|---:|---:|
| Rask.Auth | 40.6 | 36.4 | 197 |
| Rask.Testing.Playwright | 50.4 | 46.6 | 508 |
| Rask.SqlServer | 57.9 | 44.7 | 1399 |
| Rask.TypeScript.Tasks | 62.4 | 60.3 | 457 |
| Rask.Postgres | 63.4 | 53.2 | 582 |
| Rask.Auth.Client | 69.3 | 65.5 | 231 |
| Rask.Wasm.Tasks | 74.5 | 70.6 | 141 |
| Rask.Spa.Hosting | 77.1 | 61.3 | 646 |
| Rask.Wasm | 78.7 | 74.7 | 1763 |
| Rask.Cache | 80.5 | 68.2 | 447 |
| Rask.SQLite.Snapshots | 80.9 | 70.3 | 209 |
| Rask.Dashboard | 82.1 | 72.8 | 1813 |
| Rask.Outbox | 83.5 | 67.7 | 708 |
| Rask.Mail | 83.5 | 67.1 | 625 |
| Rask.Tailwind.Tasks | 84.9 | 81.7 | 557 |

## What each layer covers

| Package | Unit | Integration | E2E |
|---|---|---|---|
| Rask.Core (render, diff, routing, forms, values) | most of `Rask.Core.Tests` (render, diff codec, routing, values) | `Rask.Core.Tests` hosts, `Rask.Server.Tests` | site, server, WASM journeys |
| Rask.Data (save, rules, tenancy, migrations) | almost none: the suite runs on in-memory SQLite | `Rask.Data.Tests`, `Rask.SQLite.EntityFrameworkCore.Tests`, `Rask.SqlServer.Tests`, `Rask.Postgres.Tests` | `Rask.Providers.E2E.Tests` (SQL Server, PostgreSQL parity, release set) |
| Generators and analyzers | `Rask.Generators.Tests`, `Rask.Batteries.Generators.Tests` (driver, contains-assertions, compile checks; no snapshots) | the generated code run for real in the data and server suites | none |
| Rask.Server (live WS runtime, endpoints, auth wiring) | small | `Rask.Server.Tests` (TestServer, WebSocket frames), `Rask.Server.HotReload.Tests` | `Rask.Server.E2E.Tests` |
| Rask.Wasm | `Rask.Wasm.Tests`, `Rask.Wasm.Invariant.Tests` | prerender runs in `Rask.Wasm.Tests` | `Rask.Wasm.E2E.Tests`, site journeys |
| Rask.Old | `Rask.Old.Tests` (179 component tests) | live pages in `Rask.Old.Tests` | site journeys, Flux parity |
| Rask.Auth / Auth.Client | `PasswordHasherTests`, `SecretTokenTests`, `Auth.Client.Tests` | `Rask.Auth.Tests` (TestServer: CSRF header, sessions, passkeys, recovery, tenants) | `Rask.Server.E2E.Tests`, `Rask.Wasm.E2E.Tests` sign-in journeys |
| Rask.Cqrs | `Rask.Cqrs.Tests` | — | WASM journeys |
| Rask.Outbox / Rask.Jobs | none | `Rask.Outbox.Tests`, `Rask.Jobs.Tests` (SQLite) | `PostgresClaimTests`, `JobStopProviderTests` |
| Rask.Cli (`rask db`, `rask deploy`) | `Rask.Cli.Tests` (fake process runner, pinned argv) | local backup/restore round trips on real SQLite | `Rask.Cli.E2E.Tests` (deploy to a container host, release set) |
| Rask.Storage / WebPush | value checks | `Rask.Storage.Tests`, `Rask.WebPush.Tests` | none |

## Open gaps, by risk

### Data integrity

1. A remote `rask db restore` keeps no copy of the database it replaces.
2. A set write (`UpdateWhere`) that points a foreign key at another tenant's row; that the tenant filter scopes
   `ExecuteUpdate`/`ExecuteDelete` at all.
3. A redeploy of the same image after a failed start of an exclusive migration finds nothing pending and carries no
   `rask.rewrote` label, so a rollback past it is not refused.
4. `MomentsInUtc`: a step with no recorded zone, a machine on UTC, a zone the machine does not know;
   `SqliteMoments.Convert` leaves an unparseable value as it is and reads one with `Z` or an offset as machine-local.
5. Outbox claims racing on PostgreSQL and SQL Server (proven on SQLite only), beside `PostgresClaimTests`.
6. The declared-rule pre-check under a retrying execution strategy, outside the write's transaction (`SaveTransaction.Open`).
7. A deploy cancelled in a migration: the detached container goes on and the old colour stays stopped.
8. `AggregateSave.StageAsync` when no row exists even ignoring filters; a numbered-tenant root's save never nulling
   `TenantId`; an aggregate found in tenant A saved after `Tenant.Use(B)`.

### Security

1. `/_rask/leave` from another site (mapped with antiforgery off): one cross-site case in `HttpTransportSecurityTests`.

### Generators

1. RASK202, a type named like a lifecycle event.
2. `GatedMembersGenerator`, covered only through `OperationGeneratorTests`.

### Hosts

1. WASM file streams (`WasmFileBackend`, `WasmFileStream`, `WasmDownloadSink`): only cancellation is tested.
2. Off-thread hosting: the postMessage line and the second runtime are proven by E2E alone (`OffThreadJourneyTests`).

## Duplicates and tests to retire

Checked and kept: `AggregateSaveTests`' stale-copy and deleted-meanwhile tests against
`StaleRefusalTests`' — the first prove the raw `Save()` (versioned and unversioned), the second the
generated step entry with its rules and its sentence; the same refusal through two doors.

Candidates, to check one by one before deleting:

- `Rask.Server.E2E.Tests/KindChosenAfterRefusedSaveTests` (now a journey): the diffs-not-a-page answer is
  proven frame by frame in `Rask.Server.Tests/WebSockets/KindChosenAfterRefusedSaveFramesTests`; only the form's
  own timer, which the frame test asks for by hand, is the browser's alone.
- The three "cannot move to another tenant" variants in `TenancyTests` and
  `NumberedTenantTests.A_row_cannot_be_moved_to_another_tenant_by_an_update`: one theory.
- `JobShutdownGraceTests` vs `JobShutdownDrainTests` (in-flight job finishes; nothing claimed after stop).
- `JobRetentionTests` vs `PruneTests`.
- `Rask.Server.E2E.Tests/GuestPageTests`: the "not signed in sees the page" and "redirect by address"
  cases are proven in `Core.Tests/Authorization/GuestPageGuardTests` and `Wasm.Tests/Authentication/GuestPageTests`.
- `Rask.Server.E2E.Tests/VirtualListTests` and `Rask.Wasm.E2E.Tests/VirtualListTests` (five identical
  names): host parity on purpose; one shared parameterised suite rather than a deletion.
- `Rask.Cli.Tests/DbBackupTests.A_backup_taken_through_the_online_api_is_a_complete_readable_database`
  calls SQLite's backup API directly, not Rask's: fold its WAL claim into the restore round trip.

## Serial tests

29 collections set `DisableParallelization`; xUnit runs each alone after the parallel phase, so their
whole time adds to the wall clock. The shared cause, and the change that frees each:

| Cause | Collections | Change |
|---|---|---|
| `RaskDiagnostics.Sink` is one static | Core `ConsoleRedirect` (~245 tests), Server `DiagnosticsSink`, `HostEnvironment` (~70), Ui `AskedSearch` (96), `ChoiceOffers` (43), Testing `rask-global-diagnostics` | an `AsyncLocal` capture in front of the global sink (`RaskDiagnostics.Capture()`), used by `CapturingDiagnostics`; hosts started by a test flow the context (`PreserveExecutionContext`). Only the three `Console.SetOut` classes stay serial. |
| `Db.Configure` per `RaskApp.Build` | Server `RaskAppCollection` (25 classes, ~195 tests) | bind per request with `Db.Use` (already an `AsyncLocal`) instead of the process-wide `Configure` |
| `JSInterop`'s static session and `AppliedFrames` | Wasm `WasmSession` (46 classes, ~160 tests) | carry them on the session in the non-browser build |
| `LiveOptions.PathBase` / `MinifyScopedAssets` / `IsDevelopment` statics | Core and Server `ScopedAssets` (~240), the path-base collections | a scoped override (`AsyncLocal`) behind the three properties |
| `RouteRegistry`, `RaskCulture.IsEnabled`, `RASK_PRERENDER_OUT` (`RaskDevToolsHook.Probe` is per host since 2026-12-25: each request carries its host's) | DevTools (64), Core `RouteRegistry` (64), `Culture` (54), Wasm prerender (45) | resolve per host, or an `AsyncLocal` override, the static only as the fallback |

Real and staying serial: hot reload's `MetadataUpdater`, `ThreadPool.SetMinThreads`, the process
culture, the allocation pins, `ProcessWideDb` (its subject is `Db.Configure`), `ModelRegistry`.
