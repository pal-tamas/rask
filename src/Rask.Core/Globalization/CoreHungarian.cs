namespace Rask.Core.Globalization;

// Core's own Hungarian: the sentences a write's refusal and a field's rule say — a value object's words, a
// DataAnnotations attribute with no message of its own, Rules, a stale save, a row in use, a key no row has. They
// are Core's, not the kit's: an app that draws no Rask.Ui control (an API, a job host) still refuses in Hungarian.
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

    private static string? Text(RaskString key) => Validation(key) ?? Others(key);

    // A field's rule and a value object's words: the ValidationX keys.
    private static string? Validation(RaskString key) => key switch
    {
        RaskString.ValidationAbove => "{0} feletti értéket adjon meg.",
        RaskString.ValidationAboveAndAtMost => "{0} feletti, legfeljebb {1} értéket adjon meg.",
        RaskString.ValidationAboveAndBelow => "{0} feletti és {1} alatti értéket adjon meg.",
        RaskString.ValidationAtLeastAndBelow => "Legalább {0}, de {1} alatti értéket adjon meg.",
        RaskString.ValidationBase64 => "Érvényes Base64-kódolású szöveget adjon meg.",
        RaskString.ValidationBelow => "{0} alatti értéket adjon meg.",
        RaskString.ValidationBetween => "Az értéknek {0} és {1} között kell lennie.",
        RaskString.ValidationChangedSince => "Közben más módosította. Töltse be újra, és próbálja meg ismét.",
        RaskString.ValidationCount => "Legalább {0}, legfeljebb {1} elemet adjon meg.",
        RaskString.ValidationCreditCard => "Érvényes bankkártyaszámot adjon meg.",
        RaskString.ValidationDecimals => "Legfeljebb {0} tizedesjegy adható meg.",
        RaskString.ValidationDeletedSince => "Közben más törölte.",
        RaskString.ValidationDigits => "Legfeljebb {0} számjegy adható meg, ebből legfeljebb {1} tizedesjegy.",
        RaskString.ValidationDuplicateRow => "Ugyanaz a sor kétszer szerepel a listában.",
        RaskString.ValidationEmail => "Érvényes e-mail-címet adjon meg.",
        RaskString.ValidationExactLength => "Pontosan {0} karakter hosszúnak kell lennie.",
        RaskString.ValidationFileContent => "A fájl tartalma nem {0} fájl.",
        RaskString.ValidationFileEmpty => "A fájl üres.",
        RaskString.ValidationFileTooLarge => "A fájl legfeljebb {0} lehet.",
        RaskString.ValidationFileType => "Csak ilyen kiterjesztésű fájl választható: {0}.",
        RaskString.ValidationInUse => "Még használatban van, ezért nem törölhető. Előbb törölje a rá hivatkozó tételeket, vagy állítsa át őket máshová.",
        RaskString.ValidationInvalid => "Érvénytelen érték.",
        RaskString.ValidationLength => "Legalább {0}, legfeljebb {1} karakter hosszúnak kell lennie.",
        RaskString.ValidationMatch => "Nem egyezik a következővel: {0}.",
        RaskString.ValidationNoSuch => "Nincs ilyen {0}.",
        RaskString.ValidationNotAllowed => "Ez az érték nem adható meg.",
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
        RaskString.ValidationTooFew => "Legalább {0} elemet adjon meg.",
        RaskString.ValidationTooLong => "Maximum {0} karakter hosszúnak kell lennie.",
        RaskString.ValidationTooMany => "Legfeljebb {0} elem adható meg.",
        RaskString.ValidationTooShort => "Legalább {0} karakter hosszúnak kell lennie.",
        RaskString.ValidationUrl => "Érvényes webcímet adjon meg (http, https vagy ftp).",
        RaskString.ValidationWebAddress => "Érvényes webcímet adjon meg (http vagy https).",
        RaskString.ValidationWholeNumber => "Egész számot adjon meg.",
        _ => null,
    };

    // A key, money, a phone number and an account: the rest.
    private static string? Others(RaskString key) => key switch
    {
        RaskString.NoSuchKey => "Nincs ilyen {0}: {1}.",
        RaskString.MoneyCurrencyUnknown => "„{0}” nem ISO 4217 pénznemkód.",
        RaskString.MoneyCountryUnknown => "„{0}” nem ISO 3166-1 országkód.",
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
        RaskString.RangeOpenEnded => "{0} – határozatlan ideig",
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
