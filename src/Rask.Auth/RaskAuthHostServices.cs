using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Core.Authentication;
using Rask.Core.Globalization;
using Rask.Data;

namespace Rask.Auth;

/// <summary>
///     The parts of the accounts battery that need the renderer: an <see cref="IAuth" /> that issues its
///     session through the host's <see cref="IAuthSignIn" /> relay, and email bodies rendered from real
///     Rask components.
/// </summary>
/// <remarks>
///     Contributed from a module initializer, so <c>AddRaskAuth</c> asks <see cref="AuthHost" /> whether a host has
///     anything to add rather than naming these types itself.
/// </remarks>
internal sealed class RaskAuthHostServices : IAuthHostServices
{
    /// <summary>
    ///     Runs when this assembly is loaded, which is before any <c>AddRaskAuth</c> call in the app
    ///     that referenced it — a module initializer runs at first use of the assembly, and an app
    ///     reaches <c>AddRaskAuth</c> through it.
    /// </summary>
    // CA2255 warns that a module initializer in a library surprises its consumer. The initializer assigns
    // one property, which AddRaskAuth reads.
#pragma warning disable CA2255
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register() => AuthHost.Services = new RaskAuthHostServices();

    /// <inheritdoc />
    public void Register<TUser, TKey>(IServiceCollection services)
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IAuth, ServerAuth<TUser, TKey>>();

        // What lets a page that stays open learn its session ended elsewhere. See ISessionRevalidator.
        services.TryAddSingleton<ISessionRevalidator, SessionRevalidator>();

        // AddRaskAuth calls this BEFORE it TryAdds its plain-HTML default, so this registration is
        // the one that takes — see the note there on TryAdd being first-wins.
        services.TryAddSingleton<IAuthEmailBodies, ComponentAuthEmailBodies>();

        // What a refused name or password says, in the reader's language: the account sentences have plain English defaults.
        SayAccountRefusals();
    }

    private static void SayAccountRefusals()
    {
        AccountSentences.NameTaken = static () => RaskStrings.Get(RaskString.AccountNameTaken, AccountSentences.NameTakenMessage);
        AccountSentences.EmailTaken = static () => RaskStrings.Get(RaskString.AccountEmailTaken, AccountSentences.EmailTakenMessage);
        AccountSentences.EmailInvalid = static () => RaskStrings.Get(RaskString.AccountEmailInvalid, AccountSentences.EmailInvalidMessage);
        AccountSentences.NameLength = static max => RaskStrings.Get(RaskString.AccountNameLength, AccountSentences.NameLengthMessage, max);
        AccountSentences.PasswordTooShort = static min =>
            RaskStrings.Get(RaskString.AccountPasswordTooShort, AccountSentences.PasswordTooShortMessage, min);
        AccountSentences.PasswordTooLong = static max =>
            RaskStrings.Get(RaskString.AccountPasswordTooLong, AccountSentences.PasswordTooLongMessage, max);
    }
}
