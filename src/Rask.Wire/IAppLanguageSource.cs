namespace Rask;

/// <summary>
///     What names the app's language among its services: the culture options a host registers, whose default — else
///     first — language it is (<see cref="AppLanguage" />).
/// </summary>
internal interface IAppLanguageSource
{
    /// <summary>The app's language, as a BCP&#160;47 tag.</summary>
    string AppLanguage { get; }
}
