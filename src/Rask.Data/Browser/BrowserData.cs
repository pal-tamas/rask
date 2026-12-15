using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Core.Live;

namespace Rask.Data;

/// <summary>
///     What a Rask server host wires for Rask.Data, done by <c>AddRaskData</c> itself in a WebAssembly app: a save
///     refreshes the page's queries about what it wrote, with no app code.
/// </summary>
/// <remarks>
///     Here rather than in the <c>Rask</c> package's browser half, which the trimmer keeps whole: a reference to
///     Rask.Data from there would put EF Core in every WASM bundle, including apps with no database.
/// </remarks>
internal static class BrowserData
{
    internal static void Add(IServiceCollection services)
    {
        services.TryAddSingleton<ISessionWorkScope, BrowserDataScope>();

        // A refused id says it in the reader's language, through the strings catalog the browser build references.
        HeldRowReference.Sentence = static () =>
            Rask.Core.Globalization.RaskStrings.Get(Rask.Core.Globalization.RaskString.ValidationNotFound, HeldRowReference.Message);
        MissingSentence.Say = static name =>
            Rask.Core.Globalization.RaskStrings.InAppLanguage(Rask.Core.Globalization.RaskString.ValidationNoSuch, MissingSentence.Message, name);
        MissingSentence.SayKey = static (name, key) =>
            Rask.Core.Globalization.RaskStrings.InAppLanguage(Rask.Core.Globalization.RaskString.NoSuchKey, MissingSentence.KeyMessage, name, key);
        StaleWrite.Sentence = static () =>
            Rask.Core.Globalization.RaskStrings.Get(Rask.Core.Globalization.RaskString.ValidationChangedSince, StaleWrite.Message);
        StaleWrite.GoneSentence = static () =>
            Rask.Core.Globalization.RaskStrings.Get(Rask.Core.Globalization.RaskString.ValidationDeletedSince, StaleWrite.GoneMessage);
        UniqueNaming.Sentence = static () =>
            Rask.Core.Globalization.RaskStrings.Get(Rask.Core.Globalization.RaskString.ValidationTaken, UniqueNaming.Message);
        ModelSentences.NameTaken = static type =>
            Rask.Core.Globalization.RaskStrings.InAppLanguage(Rask.Core.Globalization.RaskString.ValidationNameTaken, ModelSentences.NameTakenMessage, type);
        ModelSentences.ValueTaken = static (member, type) =>
            Rask.Core.Globalization.RaskStrings.InAppLanguage(Rask.Core.Globalization.RaskString.ValidationValueTaken, ModelSentences.ValueTakenMessage, member, type);
        ModelSentences.TakenByAnother = static (referenced, holder) =>
            Rask.Core.Globalization.RaskStrings.InAppLanguage(Rask.Core.Globalization.RaskString.ValidationTakenByAnother, ModelSentences.TakenByAnotherMessage, referenced, holder);
        ModelSentences.InUseBy = static (deleted, referencing) =>
            Rask.Core.Globalization.RaskStrings.InAppLanguage(Rask.Core.Globalization.RaskString.ValidationInUseBy, ModelSentences.InUseByMessage, deleted, referencing);
        ModelSentences.InUse = static () =>
            Rask.Core.Globalization.RaskStrings.InAppLanguage(Rask.Core.Globalization.RaskString.ValidationInUse, ModelSentences.InUseMessage);
        ModelSentences.Overlaps = static () =>
            Rask.Core.Globalization.RaskStrings.InAppLanguage(Rask.Core.Globalization.RaskString.ValidationOverlaps, ModelSentences.OverlapsMessage);
        ModelSentences.OverlapsWith = static (row, period) =>
            Rask.Core.Globalization.RaskStrings.InAppLanguage(Rask.Core.Globalization.RaskString.ValidationOverlapsWith, ModelSentences.OverlapsWithMessage, row, period);

        // The tenant the resolver named is the page's answer, asked again at each event, not a new question per event.
        EventScopeCatalog.KeepForSession(services, typeof(ResolvedTenant));
    }
}
