<!-- Written by scripts/docs/readme.cs from the package's description. Edit that, not this file. -->
# Rask.Postgres

PostgreSQL for .NET apps on Entity Framework Core: `UseRaskPostgres(...)` is a drop-in replacement for `UseNpgsql` that applies the production session settings (`statement_timeout`, `lock_timeout`, `idle_in_transaction_session_timeout`) to every connection the context opens and turns on Npgsql's transient-failure retrying. It also implements Rask.Data's full-text search (`HasFullTextSearch`, `Search(text)`, `FullText.Highlight`/`Snippet`) on a stored generated tsvector column with a GIN index, ranked by `ts_rank_cd`. SQLite stays Rask's default; this is the door out when one box is no longer enough.

## Install

```sh
dotnet add package Rask.Postgres
```

The documentation: https://rask.sh/docs/
