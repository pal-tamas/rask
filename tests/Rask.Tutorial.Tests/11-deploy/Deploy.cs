/*
<page title="Ch 11 · Deploy" group="Tutorial" order="12"
      description="Put the app on one Linux server with a single command: the image, HTTPS, health-checked swaps, secrets, logs, rollback and a backup you tried."
      search="Tutorial: deploy a .NET app to a VPS with HTTPS" files="Deploy" />

A small Linux server, a domain and one command.

## What you need

- a server you reach with an SSH key; a new, empty one is best
- a DNS record that leads your domain to it
- Docker on your own machine, which builds the image

`rask doctor` says what is missing.

## The secrets

Put them into a file that never enters the repository, `.env.production`:

```text
Rask__Litestream__ReplicaUrl=s3://shop-backup/app
AWS_ACCESS_KEY_ID=...
AWS_SECRET_ACCESS_KEY=...
Rask__Mail__Smtp__Password=...
Rask__Push__VapidKeys__PublicKey=...
Rask__Push__VapidKeys__PrivateKey=...
Rask__Snapshots__DestinationDirectory=/data/snapshots
```

## The first time

```bash
rask deploy --host root@203.0.113.10 --domain shop.example.com --env-file .env.production
```

It prepares the server, builds the image, starts the app and gets the certificate. Then `https://shop.example.com` answers. Register:
the first account is the administrator's here as well, and `rask deploy logs` shows the token it asks for.

## Every other time

```bash
rask deploy
rask deploy status
rask deploy logs --follow
rask deploy rollback
```

The host, the domain and the path of the file are remembered in `.rask/deploy.json`. The new version gets visitors when it answers
`/health`; one that does not leaves the old one running. The database stays on the server's disk, outside the app, and new migrations run before
the new version starts.

`rask deploy --github-actions` writes a workflow that does the same after every push that passed its tests.

## The common mistake

Trying the backup on the day it is needed. Do it now: with [Litestream](https://litestream.io/install/) on your machine and the storage's keys
in the environment, `litestream restore -o copy.db s3://shop-backup/app` fetches it, and `copy.db` holds your orders. Never start a second app with the same `ReplicaUrl`: two would write one backup.

The shop is live. Every subject has a page of its own: [deploying](https://rask.sh/docs/guides/deployment/),
[data](https://rask.sh/docs/guides/data/), [jobs](https://rask.sh/docs/guides/jobs/), [testing](https://rask.sh/docs/guides/testing/).
*/
