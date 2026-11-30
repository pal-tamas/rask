namespace Rask.Background;

/// <summary>
///     The settings of every prune, by the name of the aggregate it prunes — <c>o.Prune["QueuedMail"].Keep = 60.Days</c> —
///     each made on first use, so naming one is all it takes to configure it.
/// </summary>
/// <remarks>
///     A name no <c>b.Prune(…)</c> of the app's model answers to fails the start, so a typo is never a setting that does
///     nothing. Names are read without regard to case, as configuration keys are.
/// </remarks>
public sealed class PruneSettingsByName
{
    private readonly Dictionary<string, PruneSettings> _settings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The settings of the prune of <paramref name="aggregate" />: <c>QueuedMail</c>, <c>Session</c>, <c>Visit</c>.</summary>
    /// <param name="aggregate">The pruned aggregate's type name.</param>
    public PruneSettings this[string aggregate]
    {
        get
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(aggregate);
            if (!_settings.TryGetValue(aggregate, out var settings))
            {
                settings = new PruneSettings();
                _settings[aggregate] = settings;
            }

            return settings;
        }
    }

    /// <summary>The names configured so far.</summary>
    internal IEnumerable<string> Names => _settings.Keys;

    /// <summary>The settings of <paramref name="aggregate" />, or <see langword="null" /> when none were given.</summary>
    internal PruneSettings? Find(string aggregate) => _settings.GetValueOrDefault(aggregate);
}
