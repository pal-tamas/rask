using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Core.Live;
using Rask.Data;

namespace Rask;

/// <summary>
///     What the host has to supply for the data layer to know who and which tenant the work in flight is for —
///     the same for a <c>RaskApp</c> and for a host wired by hand with <c>AddRaskData&lt;TContext&gt;(…)</c>.
/// </summary>
/// <remarks>
///     One place on purpose: the two hosts used to be free to drift, and the one an app wires itself was the one
///     that silently went without a session scope — a live page's reads then had no tenant at all.
/// </remarks>
internal static class DataHostSeams
{
    /// <summary>Registers the session scope, the principal source and what a save tells the session.</summary>
    internal static void Add(IServiceCollection services)
    {
        // Once: a host that calls AddRaskData<TContext>(…) for two contexts wires one set of seams.
        if (services.Any(static d => d.ImplementationType == typeof(SessionDataScope)))
        {
            return;
        }

        services.AddRaskData();

        // A Secret column is encrypted with the host's key ring; idempotent, as AddRask already asked for the ring. A
        // Password column is hashed with Rask.Auth's hasher, whether or not the app signs anyone in through Rask.Auth.
        services.AddDataProtection();
        services.TryAddSingleton<ISecrets, DataProtectionSecrets>();
        services.TryAddSingleton<IPasswordHashes>(Rask.Auth.AuthPasswordHashes.Instance);
        services.AddHostedService<SecretsAtStart>();

        // A form's refused id (HeldRowReference) says it in the reader's language: Rask.Data has no strings catalog of
        // its own on a server, so the host hands it Rask's.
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
        SayModelSentences();

        // A live session's reads have to see the tenant of the user that session belongs to, and a read
        // is a static call that runs outside any DI scope. This makes the session's own scope ambient
        // for the duration of its work; Rask.Server brackets with it, Rask.Data reads through it.
        services.AddSingleton<ISessionWorkScope, SessionDataScope>();

        // Scoped, because the principal it reads is: this instance belongs to one session or request, and
        // SessionDataScope above (and the request middleware below) is what makes it reachable from a
        // read, a write's tenant stamp and User.Current.
        services.AddScoped<ClaimsPrincipalSource>();
        services.AddScoped<IPrincipalSource>(static sp => sp.GetRequiredService<ClaimsPrincipalSource>());

        // A job runs signed in as the user who enqueued it, in a scope of its own (Rask.Jobs' JobPrincipal).
        services.AddScoped<IScopeUser, ScopeUser>();


        // The tenant the resolver named is the session's answer, asked again as each event starts (LiveSession):
        // an event's scope reads that answer rather than asking a resolver that may want the page's own request.
        EventScopeCatalog.KeepForSession(services, typeof(ResolvedTenant));
    }

    /// <summary>
    ///     Makes each request's services ambient for the data layer, as <see cref="SessionDataScope" /> does for
    ///     a live session's work.
    /// </summary>
    /// <remarks>
    ///     An API endpoint, a CQRS endpoint or a controller then reads <c>User.Current</c>, filters by the
    ///     tenant in flight and stamps an insert with it — none of which can take a parameter, because a read or
    ///     a factory is a static call. Placed after authentication, so the principal it hands over is real.
    /// </remarks>
    internal static void UseRequestScope(IApplicationBuilder app) =>
        app.Use(static async (context, next) =>
        {
            if (context.RequestServices.GetService<ClaimsPrincipalSource>() is { } principal)
            {
                principal.Request = context;
            }

            // OpenScope, so an app's tenant resolver (AddRaskTenant) is asked here, as the request starts.
            using (Db.OpenScope(context.RequestServices))
            using (Ambient.Enter(context.RequestAborted))
            {
                // The request's tenant and user rows, read before the endpoint can ask: Tenant.Current is then a lookup.
                await CurrentRows.Prime(context.RequestAborted).ConfigureAwait(false);
                await next(context).ConfigureAwait(false);
            }
        });

    // The sentences Rask.Data makes of the model's names (a refused delete, a name taken), in the reader's language.
    private static void SayModelSentences()
    {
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
    }
}
