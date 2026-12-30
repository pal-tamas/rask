using System.Globalization;

namespace Parcels;

/// <summary>The app's own sentences, in the reader's language.</summary>
public static class Words
{
    public static string Senders => Say("Senders", "Feladók");
    public static string Search => Say("Search by name", "Keresés név szerint");
    public static string Name => Say("Name", "Név");
    public static string Email => Say("E-mail", "E-mail");
    public static string Town => Say("Town", "Település");
    public static string Size => Say("Parcel size", "Csomag mérete");
    public static string Weight => Say("Weight (kg)", "Tömeg (kg)");
    public static string Pickup => Say("Pick-up day", "Átvétel napja");
    public static string HandedIn => Say("Handed in", "Feladva");
    public static string Contract => Say("Contract", "Szerződés");
    public static string ContractHelp => Say("Only a manager changes it.", "Csak vezető módosíthatja.");
    public static string Insured => Say("Insured", "Biztosított");
    public static string InsuredHelp => Say("Covers loss and damage on the way.", "Elveszésre és sérülésre is érvényes.");
    public static string Small => Say("Small", "Kicsi");
    public static string Medium => Say("Medium", "Közepes");
    public static string Large => Say("Large", "Nagy");
    public static string Taken => Say("Another sender has this name.", "Van már ilyen nevű feladó.");
    public static string Change => Say("Change sender", "Feladó módosítása");
    public static string ChangeHelp => Say("What the courier finds on the label.", "Ez áll a csomag címkéjén.");
    public static string Cancel => Say("Cancel", "Mégse");
    public static string Save => Say("Save", "Mentés");
    public static string Edit => Say("Edit", "Szerkesztés");
    public static string Remove => Say("Delete", "Törlés");
    public static string Actions => Say("Actions", "Műveletek");
    public static string RemoveHeading => Say("Delete this sender?", "Törlöd a feladót?");
    public static string RemoveHelp => Say("It can't be undone.", "Nem vonható vissza.");
    public static string LeaveHeading => Say("Leave without saving?", "Mentés nélkül kilépsz?");
    public static string LeaveHelp => Say("What you typed is lost.", "Amit beírtál, elvész.");
    public static string Stay => Say("Stay", "Maradok");
    public static string Leave => Say("Leave", "Kilépek");
    public static string NoneHeading => Say("No sender found", "Nincs találat");
    public static string NoneHelp => Say("Try another name.", "Próbálj más nevet.");
    public static string Previous => Say("Previous", "Előző");
    public static string Next => Say("Next", "Következő");
    public static string Added => Say("New sender", "Új feladó");

    private static string Say(string english, string hungarian) =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "hu" ? hungarian : english;
}
