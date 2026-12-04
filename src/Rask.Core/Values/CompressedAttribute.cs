namespace Rask.Values;

/// <summary>
///     Keeps a stored file type's bytes compressed (gzip) — for text that compresses well, a CSV or an XML feed — and reads
///     them back as they were given, through <c>Open()</c> and every download alike. Its <c>Size</c> and <c>Sha256</c> are
///     of the bytes as given. Not with <see cref="PublicAttribute" />: a public URL hands out the stored bytes as they are.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class CompressedAttribute : Attribute;
