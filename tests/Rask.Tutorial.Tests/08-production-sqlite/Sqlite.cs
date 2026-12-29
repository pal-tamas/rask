/*
<page title="Ch 8 · Production SQLite" group="Tutorial" order="9"
      search="Tutorial: SQLite in production, with backups" files="Sqlite" />

Products, orders, jobs and mails are all in one file, `app.db`. That is enough for the shop in production, as long as a copy of it is
somewhere else.

## What is set already

The app opens SQLite the way a web app needs it: readers go on while somebody writes, a writer waits for its turn, foreign keys hold, and
a column refuses a value of the wrong type. There is nothing to write.

## A copy elsewhere

Name a place in object storage, and every change is copied there as it happens:

```json
{ "Rask": { "Litestream": { "ReplicaUrl": "s3://shop-backup/app", "Verification": { "Enabled": true } } } }
```

On a new server with no `app.db` the app fetches the copy before it starts. `Verification` restores the copy once a day and looks into
it, because a backup nobody has restored is a hope.

The keys of the storage are no settings of the app. They come from the environment, as chapter 11 shows.

## Whole copies

Every six hours a snapshot of the whole database is kept too, the newest seven of them. Before you try something on real data, take one:

```bash
rask db backup
rask db restore shop-20300101-120000.db
```

## The common mistake

Copying `app.db` with `cp`. What was written last is in a second file beside it, so the copy may be broken. `rask db backup` takes both.

Next: [push notifications](https://rask.sh/docs/guides/09-web-push/). More:
[SQLite in production](https://rask.sh/docs/guides/sqlite/), [backups](https://rask.sh/docs/guides/sqlite-backups/).
*/
