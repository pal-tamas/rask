namespace Rask.Core.Globalization;

// Core's own Hungarian: every sentence the framework says with no kit in the app — a write's refusal and a field's rule,
// the error and not-found pages, a lost connection, a form that asks before it is left. An app that draws no control of a
// kit (an API, a job host, plain markup) still speaks Hungarian.
// Asked as a library's translations are, under the app's own catalog, and only in a language the app ships.
internal sealed class CoreHungarian : IRaskStringSource
{
    internal static readonly CoreHungarian Instance = new();

    private CoreHungarian()
    {
    }

    public string? Get(RaskString key, string cultureTag) =>
        string.Equals(cultureTag, "hu", StringComparison.OrdinalIgnoreCase)
        || cultureTag.StartsWith("hu-", StringComparison.OrdinalIgnoreCase)
            ? Text(key)
            : null;

    private static string? Text(RaskString key) => Validation(key) ?? Pages(key) ?? Forms(key) ?? Connection(key) ?? Others(key);

    // A field's rule and a value object's words: the ValidationX keys.
    private static string? Validation(RaskString key) => key switch
    {
        RaskString.ValidationChangedSince => "Közben más módosította. Töltse be újra, és próbálja meg ismét.",
        RaskString.ChangedMeanwhileReread => "Közben valaki módosította. Frissítettük – nézze át, és próbálja újra.",
        RaskString.DeletedAlready => "Ezt közben valaki már törölte.",
        RaskString.DeletedMeanwhile => "Ezt közben valaki törölte.",
        RaskString.ValidationColor => "Érvényes színt adjon meg.",
        RaskString.ValidationDate => "Érvényes dátumot adjon meg.",
        RaskString.ValidationDateMax => "Válasszon {0} vagy korábbi dátumot.",
        RaskString.ValidationDateMin => "Válasszon {0} vagy későbbi dátumot.",
        RaskString.ValidationDecimals => "Legfeljebb {0} tizedesjegy adható meg.",
        RaskString.ValidationDeletedSince => "Közben más törölte.",
        RaskString.ValidationDigits => "Legfeljebb {0} számjegy adható meg, ebből legfeljebb {1} tizedesjegy.",
        RaskString.ValidationDuplicateRow => "Ugyanaz a sor kétszer szerepel a listában.",
        RaskString.ValidationEmail => "Érvényes e-mail-címet adjon meg.",
        RaskString.ValidationFileContent => "A fájl tartalma nem {0} fájl.",
        RaskString.ValidationFileEmpty => "A fájl üres.",
        RaskString.ValidationFileTooLarge => "A fájl legfeljebb {0} lehet.",
        RaskString.ValidationFileType => "Csak ilyen kiterjesztésű fájl választható: {0}.",
        RaskString.ValidationInUse => "Még használatban van, ezért nem törölhető. Előbb törölje a rá hivatkozó tételeket, vagy állítsa át őket máshová.",
        RaskString.ValidationNoSuch => "Nincs ilyen {0}.",
        RaskString.ValidationNotFound => "Az itt kiválasztott elem nem létezik.",
        RaskString.ValidationNumber => "Számot adjon meg.",
        RaskString.ValidationNumberMax => "Az érték legfeljebb {0} lehet.",
        RaskString.ValidationNumberMin => "Az érték legalább {0} legyen.",
        RaskString.ValidationNumberRange => "A szám kívül esik a megengedett tartományon.",
        RaskString.ValidationPattern => "A megadott érték formátuma nem megfelelő.",
        RaskString.ValidationPhone => "Érvényes telefonszámot adjon meg.",
        RaskString.ValidationRangeAfter => "A kezdet ({0}) után kell lennie.",
        RaskString.ValidationRangeNotBefore => "Nem lehet a kezdet ({0}) előtt.",
        RaskString.ValidationRequired => "Kötelező kitölteni.",
        RaskString.ValidationTaxNumber => "Érvényes adószámot adjon meg, pl. {0}.",
        RaskString.ValidationIban => "Érvényes bankszámlaszámot adjon meg, pl. {0}.",
        RaskString.ValidationTaken => "Ez már foglalt.",
        RaskString.ValidationTime => "Érvényes időpontot adjon meg.",
        RaskString.ValidationTooLong => "Maximum {0} karakter hosszúnak kell lennie.",
        RaskString.ValidationTooShort => "Legalább {0} karakter hosszúnak kell lennie.",
        RaskString.ValidationWebAddress => "Érvényes webcímet adjon meg (http vagy https).",
        RaskString.ValidationWholeNumber => "Egész számot adjon meg.",
        _ => null,
    };

    // The error page, the not-found page, a page or a press that is not this reader's, and the foot of a printed page.
    private static string? Pages(RaskString key) => key switch
    {
        RaskString.ErrorHeading => "Hiba történt",
        RaskString.ErrorReference => "A hibát rögzítettük. Ha újra előfordul, erre az azonosítóra hivatkozzon: {0}",
        RaskString.ErrorReload => "Az oldal újratöltése",
        RaskString.ErrorTitle => "Alkalmazáshiba",
        RaskString.ErrorTryAgain => "Újrapróbálom",
        RaskString.HandlerFailed => "Nem sikerült. Kérjük, próbálja újra.",
        RaskString.HandlerForbidden => "Ehhez nincs jogosultsága.",
        RaskString.NotFoundBackHome => "Vissza a kezdőlapra",
        RaskString.NotFoundBody => "Ezen a címen nincs oldal: {0}",
        RaskString.NotFoundTitle => "Az oldal nem található",
        RaskString.PageForbidden => "Nincs jogosultsága az oldal megtekintéséhez.",
        RaskString.PageNotFound => "A kért oldal nem található.",
        RaskString.PdfPageNumber => "{0} / {1} oldal",
        _ => null,
    };

    // A question before an action, a form that asks before it is left, that could not save, whose record changed meanwhile.
    private static string? Forms(RaskString key) => key switch
    {
        RaskString.ConfirmHeading => "Megerősítés",
        RaskString.ConfirmYes => "Igen",
        RaskString.ConfirmNo => "Nem",
        RaskString.ConfirmLeaveHeading => "Mentetlen változások",
        RaskString.ConfirmLeaveLeave => "Igen",
        RaskString.ConfirmLeaveStay => "Nem",
        RaskString.ConfirmLeaveQuestion => "Elveti a módosításokat?",
        RaskString.FormChangedMeanwhile => "Közben valaki módosította.",
        RaskString.FormReload => "Újratöltés",
        RaskString.FormSaveFailed => "A mentés nem sikerült. Kérjük, próbálja újra.",
        _ => null,
    };

    // What the browser says while it has lost the server (ConnectionTexts).
    private static string? Connection(RaskString key) => key switch
    {
        RaskString.ConnectionAuthenticating => "Hitelesítés…",
        RaskString.ConnectionOffline => "Nincs internetkapcsolat — várakozás az újracsatlakozásra…",
        RaskString.ConnectionReconnecting => "Újracsatlakozás…",
        RaskString.ConnectionReload => "Újratöltés",
        RaskString.ConnectionRetry => "Újrapróbálás most",
        RaskString.ConnectionSessionTimedOut => "A munkamenet lejárt. A folytatáshoz töltse újra az oldalt.",
        RaskString.ConnectionStillTrying => "Az újracsatlakozás még folyamatban van…",
        RaskString.ConnectionUpdating => "Frissítés…",
        _ => null,
    };

    // A key, money, a phone number and an account: the rest.
    private static string? Others(RaskString key) => key switch
    {
        RaskString.NoSuchKey => "Nincs ilyen {0}: {1}.",
        RaskString.MoneyCurrencyUnknown => "„{0}” nem ISO 4217 pénznemkód.",
        RaskString.MoneyCountryUnknown => "„{0}” nem ISO 3166-1 országkód.",
        RaskString.CultureUnknown => "„{0}” nem olyan nyelv, amelyről a Unicode CLDR adatot ad.",
        RaskString.PhoneNationalPrefixAfterCountryCode => "A +{0} után ne írja be a {1} előhívót: {2}.",
        RaskString.MoneyPricingRate => "A nettó {0} és a bruttó {1} nem egyezik {2}% áfával.",
        RaskString.MoneyPricingNet => "A nettó {0} nem illik a bruttó {1} összeghez.",
        RaskString.MoneyCurrencyMismatch => "{0} és {1} nem számolható össze.",
        RaskString.AccountNameTaken => "Ezzel a névvel már egy másik fiók lép be.",
        RaskString.AccountEmailTaken => "Ezzel az e-mail-címmel már egy másik fiók lép be.",
        RaskString.AccountEmailInvalid => "Érvényes e-mail-címet adjon meg.",
        RaskString.AccountNameLength => "A név 1–{0} karakter lehet.",
        RaskString.AccountPasswordTooShort => "A jelszónak legalább {0} karakter hosszúnak kell lennie.",
        RaskString.AccountPasswordTooLong => "A jelszó legfeljebb {0} bájt lehet.",
        RaskString.PasskeyAlreadyAdded => "Ezen az eszközön már van azonosítókulcs.",
        RaskString.RangeOpenEnded => "{0} – határozatlan ideig",
        RaskString.HandlerChangedMeanwhile => "Közben megváltozott.",
        _ => ModelText(key),
    };

    // What a model's refusal says in the [Display] names when the app wrote no sentence (Rask.Data's ModelSentences).
    private static string? ModelText(RaskString key) => key switch
    {
        RaskString.ValidationNameTaken => "Ilyen néven már létezik {0}.",
        RaskString.ValidationValueTaken => "Ilyen {0} már létezik: {1}.",
        RaskString.ValidationTakenByAnother => "A {0} már egy másik {1}é.",
        RaskString.ValidationOverlaps => "Ez az időszak ütközik egy másikkal.",
        RaskString.ValidationOverlapsWith => "Ütközik ezzel: {0}, {1}.",
        RaskString.ValidationInUseBy => "A {0} nem törölhető, mert {1} hivatkozik rá. Előbb törölje a rá hivatkozó tételeket, vagy állítsa át őket máshová.",
        _ => Codes(key),
    };

    // A code declared in code (Rask.Values.Code): a value it does not declare, one it has retired.
    private static string? Codes(RaskString key) => key switch
    {
        RaskString.ValidationCodeUnknown => "„{0}” nem választható érték.",
        RaskString.ValidationCodeRetired => "{0} már nem választható.",
        _ => Archiving(key),
    };

    // An archived row's and an archived tenant's refusals.
    private static string? Archiving(RaskString key) => key switch
    {
        RaskString.ArchivedReadOnly => "Archiválva — csak olvasható.",
        RaskString.TenantArchived => "A fiók archiválva.",
        _ => null,
    };
}
