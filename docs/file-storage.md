# Rask.Storage — uploaded files in the database, on disk, S3 or Azure

## What is accepted, and how it is served

### The content type is sniffed

The type recorded for a file comes from its bytes — magic numbers, the WHATWG MIME Sniffing patterns for
markup, and a UTF-8 text check. The type the browser claimed is ignored. The file's extension may **narrow** a
sniffed family, never promote it: text named `.csv`, `.md` or `.json` becomes `text/csv`, `text/markdown` or
`application/json`, and a zip named `.docx`, `.xlsx` or `.pptx` becomes that Office type — but a text file
named `photo.png` is still text.

`AllowedTypes` is matched against that sniffed type, as `type/subtype` or `type/*`. Empty, the default,
accepts anything:

```csharp
builder.Services.AddRaskStorage<AppDbContext>(o =>
{
    o.AllowedTypes.Add("image/*");
    o.AllowedTypes.Add("application/pdf");
});
```

An executable renamed `invoice.pdf` is refused by that list, because its bytes don't say PDF. A family never
admits a type that can run script: `image/*` does not let SVG in — name `image/svg+xml` if you mean it.

### Stating the type yourself

Bytes your own code made — an XML return, a generated report — can carry the type you know they are. `.As(…)`
records it in place of the sniffed one:

```csharp
var saved = await Files.Save(xml, "bevallas.xml").As("application/xml");
```

The value must be a plain media type, `type/subtype`: no parameters, spaces or line breaks, because it reaches a
response header. Anything else throws `ArgumentException` before a byte is read. The stated type is still matched
against `AllowedTypes`, and `Download` and temporary URLs serve it under the same rules as a sniffed one — so
`application/xml`, like HTML and SVG, still goes out as an `application/octet-stream` attachment (below). Leave
`.As` out and the bytes decide, as before. Under `Files.Fake()` the row carries the stated type too.

### Inline or attachment

Only types a browser displays without running anything are served `inline`:

| Family | Types served inline |
| --- | --- |
| Raster images | `image/png`, `image/jpeg`, `image/gif`, `image/webp`, `image/avif` |
| Audio | `audio/mpeg`, `audio/aac`, `audio/ogg`, `audio/wav`, `audio/flac`, `audio/mp4` |
| Video | `video/mp4`, `video/quicktime`, `video/webm` |

Everything else is sent as an `attachment`, so it downloads rather than opens. HTML, SVG and XML are sent as
`application/octet-stream` as well: each can carry script, and a file a user uploaded must never run as a
page on your origin. That is why SVG, which is an image, is not on the inline list.

### Names

The name a file was uploaded with is kept only as a display name, reduced to a safe leaf: no directories, no
control characters, no quotes and no bidirectional-override characters. It never reaches a storage path —
keys are built from the id alone, as `{Prefix}public/` or `{Prefix}private/`, then `{two hex characters}/{id}` — so a name cannot choose where the
bytes land or collide with another file.

### Rejections

A file that is too large or of a type not allowed throws **`FileRejectedException`** (an
`InvalidOperationException`), and **nothing is stored**:

| Member | Meaning |
| --- | --- |
| `Reason` | `FileRejection.TooLarge` or `FileRejection.TypeNotAllowed` |
| `Size`, `Limit` | for `TooLarge`: the bytes read when the limit was passed, and the limit |
| `ContentType` | for `TypeNotAllowed`: the sniffed type |

The message is written for the developer — it names the option to change — and is safe to log: it never
repeats the uploaded file name, which is text a stranger chose. Show the user your own wording, as the
avatar picker does.

## Configuration

Every option can come from configuration under `Rask:Storage`, like every other Rask area, which is how a
deployed app picks its store without a code change. In `appsettings.json` that is
`"Rask": { "Storage": { "Provider": "S3", … } }`; in the environment, `Rask__Storage__Provider`. Code in the
configure delegate wins over configuration.

| Key | Default | Meaning |
| --- | --- | --- |
| `Rask__Storage__Provider` | `Database` | `Database`, `Disk`, `S3` or `Azure`. |
| `Rask__Storage__MaxFileSize` | `52428800` (50 MB) | The largest file accepted, in bytes. |
| `Rask__Storage__PublicBaseUrl` | — | An absolute `https` URL (a CDN or a public bucket domain) that `Url(id)` joins with the file's key. `http` is accepted only for localhost. Unset, the app serves public files itself. |
| `Rask__Storage__Prefix` | — | A key prefix, so one bucket can hold several apps (`myapp/`). The sweep never looks outside it. |
| `Rask__Storage__Disk__Root` | `/data/files` when the `/data` volume exists, else `storage/` under the content root | Where the disk provider writes. A relative path resolves against the content root; a path inside `wwwroot` is refused. |
| `Rask__Storage__S3__ServiceUrl` | — | The S3-compatible endpoint — see [providers](#s3-compatible-storage). |
| `Rask__Storage__S3__Bucket` | — | The bucket. |
| `Rask__Storage__S3__Region` | `us-east-1` | The signing region. Cloudflare R2 wants `auto`. |
| `Rask__Storage__S3__AccessKeyId`, `Rask__Storage__S3__SecretAccessKey` | — | The access key pair. |
| `Rask__Storage__S3__SessionToken` | — | Only for temporary credentials. |
| `Rask__Storage__S3__UsePathStyle` | `true` | Put the bucket in the path rather than the host name. R2 and MinIO need it. |
| `Rask__Storage__Azure__ConnectionString` | — | See [Azure Blob](#azure-blob-storage). |
| `Rask__Storage__Azure__Container` | — | The container. |

The rest of `StorageOptions` binds the same way — `AllowedTypes` (above), `OrphanGracePeriod` and
`SweepInterval` (see [the sweep](#the-orphan-sweep)) — or is set in code. The options are validated when the
app starts, so a bad value stops the boot, naming `Rask:Storage` — not the first upload in production.

Secrets go the way every other secret does: `rask deploy --env Rask:Storage:S3:SecretAccessKey=…`, remembered by
name and never by value (see [secrets](secrets.md)).

## Providers

### Disk

`Rask__Storage__Provider=Disk`: for a single box you back up with `rask db backup`, or files too large for a
database row. With no `Rask__Storage__Disk__Root` set, files go to `/data/files` when the `/data` deploy volume exists — so on a
`rask deploy` box they survive a redeploy the way the database does — and to `storage/` under the content
root otherwise.

A root inside `wwwroot` stops the boot: the static-file middleware would serve those files directly, with
none of the checks above, and an uploaded HTML page would be served as HTML from your own origin.

Know the two limits before you rely on it: files on disk are backed up **only by `rask db backup`** (not by
Litestream or snapshots), and the directory is **node-local**. Both are covered
[below](#backups-and-more-than-one-instance).

### S3-compatible storage

One provider covers every store that speaks the S3 API. Requests are signed with SigV4 in-process:

| Service | `ServiceUrl` | Notes |
| --- | --- | --- |
| AWS S3 | `https://s3.<region>.amazonaws.com` | `Region` is the bucket's region. |
| Cloudflare R2 | `https://<account-id>.r2.cloudflarestorage.com` | `Region` is `auto`; path-style (the default). |
| Backblaze B2 | `https://s3.<region>.backblazeb2.com` | An application key with S3 access. |
| MinIO | your server's URL | Path-style (the default). |
| DigitalOcean Spaces | `https://<region>.digitaloceanspaces.com` | |
| Google Cloud Storage | `https://storage.googleapis.com` | Interoperability HMAC keys, not a service-account key file. |

```bash
rask deploy --env Rask:Storage:Provider=S3 \
            --env Rask:Storage:S3:ServiceUrl=https://<account-id>.r2.cloudflarestorage.com \
            --env Rask:Storage:S3:Bucket=shop-files \
            --env Rask:Storage:S3:Region=auto \
            --env Rask:Storage:S3:AccessKeyId=… \
            --env Rask:Storage:S3:SecretAccessKey=…
```

Temporary URLs here are presigned by the provider, so downloads go straight from the bucket.

### Azure Blob Storage

Set `Rask__Storage__Azure__ConnectionString` and `Rask__Storage__Azure__Container`. The connection string's form decides
how temporary URLs work:

| Connection string | Temporary URLs |
| --- | --- |
| With `AccountName` and `AccountKey` | Signed by Azure as a service SAS; downloads go straight from the container. |
| `BlobEndpoint=…;SharedAccessSignature=…` | Through the app's own signed route — without the account key there is nothing to sign a new SAS with. |
| `UseDevelopmentStorage=true` | Azurite, for local development. |

Requests are signed with Shared Key, or carry the configured SAS.

### Database

The default. Each file's bytes go in a **`StoredFileBytes`** table beside `StoredFile`, one row per file under the
same id. It suits documents and images of a few megabytes — invoices, scans, photos — and gives one thing to back
up: the database backup is the file backup, on every host, with nothing node-local and no volume. SQL Server,
PostgreSQL and SQLite all work. For large media, or a CDN in front, choose S3 or Azure.

- **One transaction.** A save writes the bytes and the `StoredFile` row together, so there is never a row without
  bytes, or bytes a save is still about to claim. Inside `Db.Transaction` that transaction is the work's own
  ([above](transactions.md)).
- **Streamed.** The upload is spooled to a temp file (sniffed, hashed and size-checked as for every store), then
  streamed into the row on SQL Server and PostgreSQL; SQLite reads the spooled file into memory once to bind it.
  Reads stream out of the data reader. Listing files, the [dashboard](#the-operator-console) and the sweep only
  ever touch `StoredFile`, never a byte of the other table.
- **Served by the app**, through the same `/_rask/files/…` routes as the disk store — `Url(id)`, `Share(id).For(…)`
  and `Download(id)`, ranges, `ETag` (the SHA-256) and `304`s included. `PublicBaseUrl` cannot apply (no CDN reads
  a row), so setting it with this provider stops the boot.
- `MaxFileSize` still applies (50 MB by default), and is capped at 1 GB — the most SQLite and PostgreSQL keep in
  one value.

`modelBuilder.AddRaskStorage()` maps both tables, so an app on Rask's migrations gets the new table from
`rask db add AddStoredFileBytes && rask db update` and nothing else. With the provider on and `StoredFileBytes`
missing from the model, the boot stops and names the line to add.

#### An adopted database: the tables by hand

An app that keeps its own schema and runs no Rask migrations creates the two tables itself. On SQL Server, in
`dbo` with plain names — for an app whose tenants are numbered (`IBelongsTo<Tenant>`):

<!-- ddl:sqlserver-int -->
```sql
CREATE TABLE dbo.StoredFile (
    Id uniqueidentifier NOT NULL CONSTRAINT PK_StoredFile PRIMARY KEY,
    Name nvarchar(255) NOT NULL,
    ContentType nvarchar(127) NOT NULL,
    Size bigint NOT NULL,
    Sha256 nvarchar(64) NOT NULL,
    Provider nvarchar(16) NOT NULL,
    [Key] nvarchar(512) NOT NULL,
    [Public] bit NOT NULL,
    TenantId int NULL,
    CreatedAt datetime2 NOT NULL,
    UpdatedAt datetime2 NOT NULL
);
CREATE INDEX IX_StoredFile_CreatedAt ON dbo.StoredFile (CreatedAt);

CREATE TABLE dbo.StoredFileBytes (
    Id uniqueidentifier NOT NULL CONSTRAINT PK_StoredFileBytes PRIMARY KEY,
    Bytes varbinary(max) NOT NULL
);
```

A foreign key from `StoredFile.TenantId` to your own tenants table is yours to add — Rask does not model it and
never writes a tenant that is not the one in flight:

```sql
ALTER TABLE dbo.StoredFile ADD CONSTRAINT FK_StoredFile_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants (Id);
```

For an app whose tenants are `Guid`s (or that has none), the same tables with a `uniqueidentifier` tenant —
exactly the `StoredFile` table Rask has always mapped:

<!-- ddl:sqlserver-guid -->
```sql
CREATE TABLE dbo.StoredFile (
    Id uniqueidentifier NOT NULL CONSTRAINT PK_StoredFile PRIMARY KEY,
    Name nvarchar(255) NOT NULL,
    ContentType nvarchar(127) NOT NULL,
    Size bigint NOT NULL,
    Sha256 nvarchar(64) NOT NULL,
    Provider nvarchar(16) NOT NULL,
    [Key] nvarchar(512) NOT NULL,
    [Public] bit NOT NULL,
    TenantId uniqueidentifier NULL,
    CreatedAt datetime2 NOT NULL,
    UpdatedAt datetime2 NOT NULL
);
CREATE INDEX IX_StoredFile_CreatedAt ON dbo.StoredFile (CreatedAt);

CREATE TABLE dbo.StoredFileBytes (
    Id uniqueidentifier NOT NULL CONSTRAINT PK_StoredFileBytes PRIMARY KEY,
    Bytes varbinary(max) NOT NULL
);
```

There is deliberately no foreign key between the two tables: deleting a file removes its row, then its bytes, and
bytes left behind by a failure are what [the sweep](#the-orphan-sweep) removes.

### Changing provider

Changing `Rask__Storage__Provider` does **not** move existing files. Each row records the provider its bytes were
written to, so a file is never looked for in the wrong store: a call for a row from the old provider
throws, naming both providers, and the file routes answer `404`. There is no migration tool — pick the
production store before the first upload you intend to keep.

**An app from before Database was the default** (its rows say `Disk`) sets `Rask__Storage__Provider=Disk` to keep
serving them — or moves the files into the database and starts the new default with none on disk.

## Files and tenants

In an app with [multi-tenancy](multi-tenancy.md), a file belongs to the tenant that saved it. The row records
the tenant in flight at the save — the signed-in user's, or a `Tenant.Use` scope — and the places a file is
reached by its id are scoped to it: looking the row up, opening its bytes, handing out a temporary URL and
deleting it. One tenant holding another tenant's file id gets the same answer as for an id that does not
exist. A file saved by the host itself, with no tenant in flight, belongs to nobody, and is reached only with
no tenant in flight.

The table is deliberately not partitioned with a query filter, the way an app's own tenant-scoped tables are:
the orphan sweep has to see every tenant's rows to decide which bytes are unreferenced, and a filter would hide
them — leaving other tenants' files on disk for ever while the sweep reported nothing to do.

**The tenant column follows your tenants.** `StoredFile.TenantId` is a `Guid?` in C#, the type the framework carries a tenant in. Its
column is a `uniqueidentifier` (a `uuid`, SQLite text) — unless every tenant-scoped table in the model numbers its
tenants (`IBelongsTo<Tenant>`, or a declared `int? TenantId`): then it is an `int` column holding the number itself,
`42` for `Tenant.Use(42)` — or a `bigint` for `IBelongsTo<Tenant>`. A model with no tenant-scoped table, or with tables
of more than one kind, keeps the `Guid` column. `modelBuilder.AddRaskStorage()` reads this off the model, before or
after `ApplyRaskConventions`. In a numbered app, a tenant in flight that is not a number is refused rather than
compared.

## The orphan sweep

A hosted service runs about a minute after the app starts and then every `SweepInterval` (24 hours by
default), and removes bytes that have **no row** and
are older than `OrphanGracePeriod` (24 hours by default, at least 5 minutes — longer than any save could still
be in flight between writing the bytes and the row). It is built to do nothing rather than the wrong thing:

- **It fails closed.** Any database error ends the sweep with nothing deleted.
- **It only touches its own keys** — the `{prefix}{public|private}/{two hex}/{id}` layout under the configured prefix. Other
  objects in the same bucket are never considered.
- **It refuses a mass delete.** When a sweep would remove more than 100 objects *and* more than 10% of what it
  looked at, it deletes nothing and logs an error. That shape is the signature of the wrong database (an empty
  or restored `app.db`) or of two environments sharing one bucket and prefix — give each environment its own
  `Prefix`.
- **It deletes nothing against an empty table**, whatever the numbers — an app pointed at a fresh database sees
  every object as an orphan.
- **On the Database provider** it removes `StoredFileBytes` rows whose `StoredFile` row is gone, with no grace
  period to wait out: a save writes both in one transaction, so there are no bytes in flight.
- **On S3 or Azure it needs a `Prefix` to delete anything.** Without one it only logs what it found, and the app
  warns at startup: a bucket is easily shared by two environments, and a key's shape alone cannot tell this
  app's orphans from another app's files. Set `Rask__Storage__Prefix` for each environment.

## Backups, and more than one instance

**On the default Database provider the files are rows in the database,** so every backup of it — `rask db backup`,
Litestream, snapshots, a server's own — holds them. The rest of this section is about **Disk**.

**On Disk, `rask db backup` takes the files with the database; nothing else does.** The `StoredFile` rows live in
`app.db` and the bytes live in the disk root, so a backup of one without the other restores rows pointing at
files that are no longer there. `rask db backup` (locally and `--remote`) archives the disk root beside the
database copy — `shop-20260805-081500.db` comes with `shop-20260805-081500.files.tgz` — and `rask db restore`
puts both back when it finds the archive beside the file you name
([Backup and restore](cli.md#backup-and-restore)). The files are archived *after* the database is copied: a save
writes its bytes before its row, so every row in the copy has its bytes in the archive, and bytes saved in between
are orphans the sweep removes. The archive is the same wherever it was taken — its entries sit under `files/` — so a
backup taken on a laptop restores on the host and the other way round, and what a remote restore puts back belongs to
the app's user, not to root. (A backup an older CLI took on a laptop holds the files at the top of the archive and still restores; one whose
storage root held nothing but a top-level `files/` folder — a custom key prefix of `files/` — restores one level too
deep, so take it again with this CLI.)

Litestream and SQLite snapshots copy `app.db` alone. An app that relies on them for disaster recovery, or
that uploads files it can't afford to lose between backups, should use the Database provider (the default), where the
bytes are in `app.db` too, or S3 or Azure, where their durability is the provider's.

**A database restored without its files says so.** The storage sweep also looks for disk rows older than the
grace period whose bytes are gone, and logs a warning with their count and the first few ids; `rask db restore`
prints the same check when it finishes. Rows are reported, never deleted — the fix is to restore the files.

A remote backup archives `/data/files`, where the disk provider writes on a `rask deploy` box, when the volume has
it; a local one archives the disk root when `appsettings` sets `Rask:Storage:Provider` to `Disk`. An app that sets
`Rask__Storage__Disk__Root` somewhere else on the host keeps its files outside what the backup can see.

**The disk store is node-local.** A file saved on one host does not exist on another, and routing a visitor
back to the same host doesn't help, because a file is read by people other than the one who uploaded it. Run
more than one instance only with S3, Azure or the Database provider — and, for app-signed temporary links, a shared Data Protection
key ring. See [scaling](scaling.md#if-you-run-more-than-one-host-anyway).

## The operator console

The [dashboard](dashboard.md) at `/_rask` gains a read-only **Storage** tab at `/_rask/storage`: how many files
and bytes are stored, how many are public, usage per provider, and a searchable list of recent files. When
files are on disk it says so, because that is the one state in which no backup covers them. The
`/_rask/files/…` prefix is reserved for the file routes.

## Security notes

- **The browser's word is never used.** The content type is sniffed, the name is reduced to a display leaf,
  and the size is enforced while copying.
- **An upload can't become a page on your origin.** Only raster images, audio and video are served inline;
  HTML, SVG and XML go out as `application/octet-stream`; every response carries `nosniff` and a sandboxing
  Content-Security-Policy; and a disk root inside `wwwroot` is refused.
- **The file routes allow anonymous requests.** The public flag or the signed token *is* the authorization — a
  fallback authorization policy would otherwise break every `<img>` pointing at them. On a hand-wired host you
  can chain your own conventions onto them, such as a rate limit:
  `app.MapRaskStorage().RequireRateLimiting("files")`.
- **Private files go through your code.** Use `Download` from an endpoint that has already checked the user,
  or a short-lived `Share(id).For(…)`. Remember that a provider-signed link can't be withdrawn early, and that
  `PublicBaseUrl` exposes every key the bucket serves.
- **Failures say little to strangers.** Every "no" from the file routes is the same `404`, and
  `FileRejectedException`'s message never repeats the uploaded name.

## Limits

- **Server-only.** `Rask.Storage` runs in the ASP.NET host, not in the browser: a WebAssembly page uploads to
  the server, which saves the file. That host is the `server` template's, or
  any `RaskApp`.
- **One object per file, no multipart upload.** A single object is at most 5 GiB on S3, 5000 MiB on Azure and
  1 GB in the database, so a `MaxFileSize` above the chosen provider's ceiling stops the boot.
- **No image processing.** No resizing, no thumbnails, no format conversion.
- **Disk files are backed up only by `rask db backup` and don't span instances** — see [above](#backups-and-more-than-one-instance).
- **One store per app,** and changing it doesn't move what is already stored.
