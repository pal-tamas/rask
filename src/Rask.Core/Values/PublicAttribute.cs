namespace Rask.Values;

/// <summary>
///     Lets anyone with its link fetch a stored file of this type — an avatar, a product photo — through a public URL
///     (<c>Files.Url(id)</c>, or a CDN's). Without it a stored file is reached only through its holder's read rights.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class PublicAttribute : Attribute;
