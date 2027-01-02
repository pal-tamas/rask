<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Storage

File upload storage for ASP.NET Core and .NET: keep user uploads on disk, in S3-compatible storage, in Azure Blob Storage or in your own SQL Server, PostgreSQL or SQLite database, with a row per file in your database. Save an upload in one call and get back a StoredFile row on the application's own database; hand out a public URL, a temporary URL that expires, or a download behind your own authorization check. Files go to a directory on the deploy volume by default, or to S3-compatible storage (AWS, Cloudflare R2, Backblaze B2, MinIO), Azure Blob Storage or a table in the application database by configuration — with no cloud SDK behind it. Content types are sniffed from the bytes rather than trusted from the browser, and only images, audio and video are ever served inline. Server-side; pairs with EF Core and SQLite.

Files the app keeps: an upload, a report, a scan. They live in the app's own database until you name a disk, an S3 bucket or Azure, and an aggregate can hold one as a property.

```csharp
public sealed partial record PlateNumber(string Value) : Text(Value, MaxLength: 20);
public sealed partial record Scan(Upload File) : FileValue(File, MaxSize: 10.Megabytes, Types: [".pdf", ".jpg"]);

public sealed partial class Vehicle : Aggregate<VehicleId>
{
    public PlateNumber Plate { get; private set; }
    public Attachment? Papers { get; private set; }

    public static Task<Vehicle> Create(CreateRequest r) => Create<Vehicle>(r);

    public void Attach(Scan scan) => Papers = Attachment.Of(scan);
}

public sealed partial class PhotoPicker : Component
{
    private string? _photo;

    protected override Component? Render() =>
    [
        Input.Of<string>().Type(InputType.File).OnFiles(Keep),
        _photo is null ? null : Img.Src(_photo).Alt("The photo you chose")
    ];

    private async Task Keep(IReadOnlyList<IRaskFile> picked)
    {
        if (picked is [var file, ..])
        {
            var saved = await Files.Save(file.OpenReadStream, file.Name, file.Size).Public();
            _photo = Files.Url(saved.Id);
        }
    }
}
```

| Write | What it does |
|---|---|
| `Files.Save(file.OpenReadStream, file.Name, file.Size)` | keeps an upload, inside its handler |
| `Files.Save(stream, "report.pdf")` | keeps what the app made |
| `.Public()`, then `Files.Url(id)` | an address anybody may open |
| `Files.Share(id)` | an address that ends by itself |
| `Files.Download(id)` | the answer of an endpoint of yours, after your own check |
| `Files.OpenRead(id)`, `Files.Delete(id)` | its bytes, and its end |

## A file of a row

Declare what is accepted as a `FileValue`, take it in a method and hold an `Attachment`, as below. A form over the method shows a field for the file, the file is saved with the row, and goes when the row lets go of it.

The type of a file is read from its bytes, not from what the browser says. A user finds the files of their own tenant alone. `Rask:Storage` in `appsettings.json` has the largest size and the types allowed.

## What a browser is sent

Raster images, sound and video open in the browser; anything else is a download, and HTML, SVG and XML never open on your origin. The name a file came with is only shown, never part of where it is kept. What your own code made may say what it is: `Files.Save(xml, "return.xml").As("application/xml")`.

A file too large or of a type not allowed is a `FileRejectedException` and nothing is kept. Its `Reason` says which, for the sentence you show. An allowed `image/*` does not let SVG in: that one is named, `image/svg+xml`.

Where the bytes go, and what a backup holds, is [where files are kept](https://rask.sh/docs/file-providers/).

## The common mistake

Keeping the picked file for later. It can be read only until its handler returns: save it there and keep the id.

## `Files`

| | |
|---|---|
| `Files.Save(Func<long, CancellationToken, Stream> openRead, string name, long size)` | Stores an upload and records it. Pass the opener as a method group — `file.OpenReadStream` — and Rask calls it once, with the storage limit. |
| `Files.Save(Stream content, string name)` | Stores `content` under the display name `name`. |
| `Files.Get(Guid id)` | The row for `id`, or `null` when there is none. |
| `Files.OpenRead(Guid id)` | Opens the file's bytes, or `null` when there is no such file. The caller owns the stream. |
| `Files.Delete(Guid id)` | Removes the file. `false` when there was no such file. |
| `Files.Url(Guid id)` | The public URL of a file saved with `.Public()`. Reads nothing, so it is free in a render. |
| `Files.Share(Guid id)` | A link to any file that stops working after the `For` step: `Share(id).For(15.Minutes)`. It cannot be taken back sooner. |
| `Files.Download(Guid id)` | A response that streams the file, for an endpoint that has checked the caller may see it. |

## Settings

In `appsettings.json`, or in the environment with `__` for each colon: `Rask__Uploads__MaxFileSize`.

| `Rask:Uploads` | Default | |
|---|---|---|
| `MaxFileSize` | `50 MB` | The largest single file accepted, in bytes. A larger one is rejected with `413` before the body is read. |
| `MaxFilesPerRequest` | `16` | How many files one request may carry. |
| `MaxBytesPerSession` | `256 MB` | How many bytes of uploads one session may hold at once; a request over it is answered with `413`. A file is let go once its event has run. `0` is no limit. |

More guides of this package:

- [Where files are kept](https://rask.sh/docs/file-providers/)

## Install

```sh
dotnet add package Rask.Storage
```

The whole guide: https://rask.sh/docs/file-storage/
