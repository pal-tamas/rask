using System.Globalization;
using Rask.Storage.Upload;

namespace Rask.Storage;

/// <summary>
///     Where the app's files are kept: its own database, unless a setting names a disk, a bucket or Azure. The calls stay the same, and
///     each file remembers where it was put.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term><c>Provider</c></term><description>For</description></listheader>
///         <item><term><c>Database</c></term><description>documents and images of some megabytes: the database's backup holds them, and every instance of the app sees them</description></item>
///         <item><term><c>S3</c></term><description>large files, or a CDN before them: AWS S3, Cloudflare R2, Backblaze B2, MinIO, Google Cloud Storage</description></item>
///         <item><term><c>Azure</c></term><description>the same, in a blob container</description></item>
///         <item><term><c>Disk</c></term><description>one server alone, in <c>/data/files</c> on its volume</description></item>
///     </list>
///     <para>
///         Keys and secrets come from the environment, as <see href="https://rask.sh/docs/guides/secrets/">every secret</see> does. The
///         settings are checked as the app starts, and a bucket without its keys leaves the files in the database. Choose before the first file you mean to keep: a changed provider moves none, and a
///         file of the one before is not found.
///     </para>
///     <para><b>Backups</b></para>
///     <para>
///         In the database the files are in each of its backups. On a disk only <c>rask db backup</c> takes them along: Litestream and
///         snapshots copy the database alone, and what is restored without its files is said in the log. A bucket is the provider's to
///         keep.
///     </para>
///     <para><b>Bytes nobody owns</b></para>
///     <para>
///         Once a day a sweep removes bytes that have no row and are older than <c>OrphanGracePeriod</c>. It deletes nothing when the
///         database fails, when the table is empty, or when over a hundred files and a tenth of all would go: that is the wrong database.
///         In a bucket it needs a <c>Prefix</c> of this app's own.
///     </para>
///     <para><b>A schema you keep by hand</b></para>
///     <para>
///         Rask's migrations add the two tables. An app without them creates both, here for SQL Server; <c>TenantId</c> has the type
///         of your tenants' id, and is a <c>uniqueidentifier</c> in an app that has none:
///     </para>
///     <code lang="sql">
/// CREATE TABLE dbo.StoredFile (
///     Id uniqueidentifier NOT NULL CONSTRAINT PK_StoredFile PRIMARY KEY,
///     Name nvarchar(255) NOT NULL,
///     ContentType nvarchar(127) NOT NULL,
///     Size bigint NOT NULL,
///     Sha256 nvarchar(64) NOT NULL,
///     Provider nvarchar(16) NOT NULL,
///     [Key] nvarchar(512) NOT NULL,
///     [Public] bit NOT NULL,
///     TenantId int NULL,
///     CreatedAt datetime2 NOT NULL,
///     UpdatedAt datetime2 NOT NULL
/// );
/// CREATE INDEX IX_StoredFile_CreatedAt ON dbo.StoredFile (CreatedAt);
///
/// CREATE TABLE dbo.StoredFileBytes (
///     Id uniqueidentifier NOT NULL CONSTRAINT PK_StoredFileBytes PRIMARY KEY,
///     Bytes varbinary(max) NOT NULL
/// );
///     </code>
///     <para><b>The common mistake</b></para>
///     <para>
///         A folder inside <c>wwwroot</c>. The web server would hand every file to anybody, so the app does not start with one.
///     </para>
/// </remarks>
/// <example>
///     <code lang="json">
/// {
///   "Rask": {
///     "Storage": {
///       "Provider": "S3",
///       "Prefix": "shop/",
///       "S3": {
///         "ServiceUrl": "https://s3.eu-central-1.amazonaws.com",
///         "Region": "eu-central-1",
///         "Bucket": "shop-files"
///       }
///     }
///   }
/// }
///     </code>
/// </example>
/// <page address="file-providers" title="Where files are kept" group="Backend services" order="7" steps="none" description="Keep a .NET app's files in its own database, on a disk, in an S3 bucket or in Azure Blob Storage: one setting, the same calls, and what a backup holds." search="File storage in .NET: database, S3, Azure or disk" />
/// <settings section="Rask:Storage" page="file-providers" says="where files are kept" />
public sealed class StorageOptions
{
    /// <summary>The default <see cref="MaxFileSize"/>: 50 MB, the same as the server's upload limit.</summary>
    public const long DefaultMaxFileSize = 50 * 1024 * 1024;

    /// <summary>
    /// Where the bytes go. Default <see cref="StorageProvider.Database"/>: the app's own database, so its backup holds the
    /// files and no volume is needed. <c>Disk</c>, <c>S3</c> and <c>Azure</c> are the others.
    /// </summary>
    public StorageProvider Provider { get; set; } = StorageProvider.Database;

    /// <summary>
    /// The largest file accepted, in bytes. Default 50 MB. Configuration: <c>Rask__Storage__MaxFileSize</c>. The
    /// transport has its own limit too — raise the server's upload limit alongside this one.
    /// </summary>
    public long MaxFileSize { get; set; } = DefaultMaxFileSize;

    /// <summary>
    /// The media types accepted, as <c>type/subtype</c> or <c>type/*</c> — matched against the type sniffed
    /// from the bytes. Empty (the default) accepts anything.
    /// </summary>
    public IList<string> AllowedTypes { get; } = [];

    /// <summary>
    ///     The address public files are served from, a CDN or a public bucket, better not the app's own. Unset, the app serves them.
    ///     Let the public read <c>{Prefix}public/</c> only: private files are under <c>{Prefix}private/</c>.
    /// </summary>
    public string? PublicBaseUrl { get; set; }

    /// <summary>
    ///     What every key begins with, so that one bucket holds several apps: <c>"shop/"</c>. In a bucket the orphan sweep deletes
    ///     nothing until it is set.
    /// </summary>
    public string Prefix { get; set; } = "";

    /// <summary>
    /// How old bytes with no row must be before the sweep removes them. Default 24 hours, at least 5
    /// minutes — longer than any save could still be in flight.
    /// </summary>
    public TimeSpan OrphanGracePeriod { get; set; } = TimeSpan.FromHours(24);

    /// <summary>How often the orphan sweep runs. Default 24 hours.</summary>
    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromHours(24);

    /// <summary>The <see cref="StorageProvider.Disk"/> settings.</summary>
    public DiskStorageOptions Disk { get; } = new();

    /// <summary>The <see cref="StorageProvider.S3"/> settings.</summary>
    public S3StorageOptions S3 { get; } = new();

    /// <summary>The <see cref="StorageProvider.Azure"/> settings.</summary>
    public AzureStorageOptions Azure { get; } = new();

    /// <summary>
    /// Why the files are kept in the database although <see cref="Provider"/> named a bucket: the keys it waits on, or
    /// <see langword="null"/> when the provider is the one configured.
    /// </summary>
    /// <remarks>
    /// An app pointed at <see cref="StorageProvider.S3"/> without <c>Rask__Storage__S3__AccessKeyId</c> and
    /// <c>…__SecretAccessKey</c>, or at <see cref="StorageProvider.Azure"/> without <c>Rask__Storage__Azure__ConnectionString</c>,
    /// still starts: its files go to the default, <see cref="StorageProvider.Database"/>, until the keys are set, and the
    /// dashboard says so. Settled when the options are built; never read from configuration.
    /// </remarks>
    public string? MissingKeys { get; internal set; }

    /// <summary>The deploy volume <c>rask deploy</c> mounts; a seam so tests never write to a real one.</summary>
    internal string DataVolume { get; set; } = "/data";

    internal const string MinimumGracePeriodText = "5 minutes";

    /// <summary>The largest value SQLite and PostgreSQL keep in one column (about 1 GB); SQL Server's is 2 GB.</summary>
    internal const long MaxDatabaseBytes = 1_000_000_000;

    /// <summary>The largest object one write to <paramref name="provider"/> can create.</summary>
    internal static long MaxSinglePutBytes(StorageProvider provider) => provider switch
    {
        StorageProvider.S3 => S3StorageOptions.MaxSinglePutBytes,
        StorageProvider.Azure => AzureStorageOptions.MaxSinglePutBytes,
        StorageProvider.Database => MaxDatabaseBytes,
        _ => long.MaxValue,
    };

    /// <summary>
    /// Keeps the files in the database — the default provider — when <see cref="Provider"/> names a bucket whose keys are
    /// not set, recording which in <see cref="MissingKeys"/>: a fresh clone of an app configured for S3 starts without the
    /// secrets. A <see cref="PublicBaseUrl"/> is dropped with it, since no CDN can read a row.
    /// </summary>
    internal void FallBackWithoutKeys()
    {
        MissingKeys = Provider switch
        {
            StorageProvider.S3 when string.IsNullOrWhiteSpace(S3.AccessKeyId) && string.IsNullOrWhiteSpace(S3.SecretAccessKey) =>
                "Rask:Storage:Provider is S3, but Rask:Storage:S3:AccessKeyId and Rask:Storage:S3:SecretAccessKey are not set, "
                + "so files are kept in the database",
            StorageProvider.Azure when string.IsNullOrWhiteSpace(Azure.ConnectionString) =>
                "Rask:Storage:Provider is Azure, but Rask:Storage:Azure:ConnectionString is not set, so files are kept in the database",
            _ => null,
        };

        if (MissingKeys is not null)
        {
            Provider = StorageProvider.Database;
            PublicBaseUrl = null;
        }
    }

    /// <summary>Checks the options and normalizes the ones with a canonical form. Throws naming what to change.</summary>
    internal void Validate(string? webRootPath)
    {
        if (MaxFileSize <= 0)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"StorageOptions.MaxFileSize is {MaxFileSize}; it must be a positive number of bytes (Rask__Storage__MaxFileSize)."));
        }

        if (OrphanGracePeriod < TimeSpan.FromMinutes(5))
        {
            throw new InvalidOperationException(
                $"StorageOptions.OrphanGracePeriod must be at least {MinimumGracePeriodText}, so the sweep can never remove a file whose save is still in flight.");
        }

        // PeriodicTimer rejects an interval above (uint.MaxValue - 1) ms (~49.7 days).
        if (SweepInterval <= TimeSpan.Zero || SweepInterval.TotalMilliseconds > uint.MaxValue - 1)
        {
            throw new InvalidOperationException("StorageOptions.SweepInterval must be positive and at most 49 days.");
        }

        if (AllowedTypes.FirstOrDefault(type => !MediaType.IsValid(type, family: true)) is { } notAType)
        {
            throw new InvalidOperationException(
                $"StorageOptions.AllowedTypes contains '{notAType}', which is not a media type. Name types, not extensions: "
                + "o.AllowedTypes.Add(\"application/pdf\"), or a family: o.AllowedTypes.Add(\"image/*\").");
        }

        Prefix = NormalizePrefix(Prefix);
        PublicBaseUrl = NormalizePublicBaseUrl(PublicBaseUrl);

        switch (Provider)
        {
            case StorageProvider.Disk:
                ValidateDiskRoot(webRootPath);
                break;
            case StorageProvider.S3:
                S3.Validate();
                break;
            case StorageProvider.Azure:
                Azure.Validate();
                break;
            case StorageProvider.Database:
                ValidateDatabase();
                break;
            default:
                throw new InvalidOperationException(
                    $"StorageOptions.Provider is {Provider}, which is not a storage provider. Use one of: "
                    + string.Join(", ", Enum.GetNames<StorageProvider>()) + ".");
        }

        var singlePut = MaxSinglePutBytes(Provider);
        if (MaxFileSize > singlePut)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"StorageOptions.MaxFileSize is {MaxFileSize} bytes, but one upload to {Provider} is limited to {singlePut} "
                + $"and multipart upload is not supported. Lower it with o.MaxFileSize, or Rask__Storage__MaxFileSize."));
        }
    }

    // Nothing to connect to beyond the app's own context; only a public base URL cannot work, since no CDN or bucket
    // domain can read a row.
    private void ValidateDatabase()
    {
        if (PublicBaseUrl is not null)
        {
            throw new InvalidOperationException(
                "StorageOptions.PublicBaseUrl is set, but files kept in the database are served by the app itself, at "
                + "/_rask/files/public/{id}. Remove Rask__Storage__PublicBaseUrl, or keep the files in S3 or Azure.");
        }
    }

    private void ValidateDiskRoot(string? webRootPath)
    {
        var root = Disk.Root ?? throw new InvalidOperationException("The disk root was not resolved.");

        if (string.IsNullOrEmpty(webRootPath))
        {
            return;
        }

        // Anything under wwwroot is served by the static-file middleware with none of the checks the file
        // routes apply — an uploaded HTML page would be served as HTML, from the app's own origin.
        var web = Path.TrimEndingDirectorySeparator(Path.GetFullPath(webRootPath)) + Path.DirectorySeparatorChar;
        var files = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        if (files.StartsWith(web, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"The storage directory '{root}' is inside the web root '{webRootPath}', where the static-file middleware "
                + "would serve uploads with none of Rask.Storage's checks. Point Rask__Storage__Disk__Root outside wwwroot.");
        }
    }

    private static string NormalizePrefix(string? prefix)
    {
        var trimmed = (prefix ?? "").Trim();
        if (trimmed.Length == 0)
        {
            return "";
        }

        if (!trimmed.EndsWith('/'))
        {
            trimmed += "/";
        }

        if (!KeyLayout.IsValidPrefix(trimmed))
        {
            throw new InvalidOperationException(
                $"StorageOptions.Prefix '{prefix}' can only use lowercase letters, digits, '.', '_', '-' and '/' between "
                + "non-empty segments, like o.Prefix = \"myapp/\" (Rask__Storage__Prefix).");
        }

        return trimmed;
    }

    private static string? NormalizePublicBaseUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            || !(string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
                || (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) && uri.IsLoopback))
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0)
        {
            throw new InvalidOperationException(
                $"StorageOptions.PublicBaseUrl '{value}' must be an absolute https URL with no query or fragment, like "
                + "o.PublicBaseUrl = \"https://files.example.com/\" (Rask__Storage__PublicBaseUrl). http is accepted only for localhost.");
        }

        var text = uri.GetLeftPart(UriPartial.Path);
        return text.EndsWith('/') ? text : text + "/";
    }
}
