<!-- Written by scripts/docs/readme.cs from the package's description. Edit that, not this file. -->
# Rask.SqlServer

SQL Server for .NET apps on Entity Framework Core: `UseRaskSqlServer(...)` is a drop-in replacement for `UseSqlServer` that applies `SET XACT_ABORT ON` and a `LOCK_TIMEOUT` on every connection the context opens, sets a client command timeout, turns on transient-failure retrying, and fits Rask's cache key inside SQL Server's index key limit. SQLite stays Rask's default; this is for when SQL Server is the house database.

## Install

```sh
dotnet add package Rask.SqlServer
```

The documentation: https://rask.sh/docs/
