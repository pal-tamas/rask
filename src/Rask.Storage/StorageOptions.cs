using System.Globalization;
using Rask.Storage.Upload;

namespace Rask.Storage;

/// <summary>
/// Where files go and what is accepted. The provider and its settings, the size limit, the prefix and the public
/// base URL can also come from configuration under <c>Rask:Storage</c> (<c>Rask__Storage__Provider</c>,
/// <c>Rask__Storage__MaxFileSize</c>, <c>Rask__Storage__S3__Bucket</c>, …); code set here wins over configuration.
/// <see cref="AllowedTypes"/> and the sweep's timings are set in code.
/// </summary>
public sealed class StorageOptions
{
    /// <summary>The default <see cref="MaxFileSize"/>: 50 MB, the same as the server's upload limit.</summary>
    public const long DefaultMaxFileSize = 50 * 1024 * 1024;

    /// <summary>
    /// Where the bytes go. Default <see cref="StorageProvider.Database"/>: the app's own database, so its backup holds the
    /// files and no volume is needed. Configuration: <c>Rask__Storage__Provider</c> (<c>Disk</c>, <c>S3</c>, <c>Azure</c>).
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
    /// An absolute URL that public files are served from — a CDN or a public bucket domain — which
    /// <see cref="IFiles.Url"/> joins with the file's key. Unset, the app serves them itself.
    /// Configuration: <c>Rask__Storage__PublicBaseUrl</c>. Prefer an origin other than the app's own.
    /// <para>
    /// Grant public read on <c>{Prefix}public/</c> only. Private files are kept under <c>{Prefix}private/</c>, and a
    /// private file's key is visible in its temporary URL — a policy covering both would make that link permanent.
    /// </para>
    /// </summary>
    public string? PublicBaseUrl { get; set; }

    /// <summary>
    /// A key prefix, so one bucket can hold several apps (<c>"myapp/"</c>). Default empty. The orphan sweep
    /// only ever looks under it — and on S3 or Azure it deletes nothing until one is set, because a key's shape
    /// alone cannot tell this app's orphans from another environment's files. Configuration: <c>Rask__Storage__Prefix</c>.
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
