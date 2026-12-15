namespace GreekAIFlow.App;

/// <summary>Menu and message texts, in Greek when Windows is in Greek, otherwise in English.</summary>
internal static class Texts
{
    public static readonly bool Greek = (Win32.GetUserDefaultUILanguage() & 0x3FF) == 0x08;

    public static string Name => "Greek AI Flow";
    public static string TipOn => Greek ? "Greek AI Flow: ενεργό" : "Greek AI Flow: on";
    public static string TipOff => Greek ? "Greek AI Flow: σε παύση" : "Greek AI Flow: paused";
    public static string TipOffHere(string app) => Greek ? $"Greek AI Flow: κλειστό στο {app}" : $"Greek AI Flow: off in {app}";
    public static string TurnOff => Greek ? "Παύση" : "Pause";
    public static string TurnOn => Greek ? "Ενεργοποίηση" : "Turn on";
    public static string WithHotkey(string text) => text + "\tCtrl+Alt+G";
    public static string OffIn(string app) => Greek ? $"Κλειστό στο {app}" : $"Keep off in {app}";
    public static string Spelling => Greek ? "Διόρθωση ορθογραφίας και τόνων" : "Fix Greek spelling and accents";
    public static string SwitchKeyboard => Greek ? "Αλλαγή πληκτρολογίου μετά τη διόρθωση" : "Switch the keyboard after a fix";
    public static string DoubleShift => Greek ? "Δύο φορές Shift: αλλάζει τη γλώσσα της λέξης" : "Shift twice: swap the last word's language";
    public static string Hotkey => Greek ? "Συντόμευση Ctrl+Alt+G για παύση" : "Ctrl+Alt+G pauses and resumes";
    public static string Startup => Greek ? "Εκκίνηση με τα Windows" : "Start with Windows";
    public static string Options => Greek ? "Επιλογές" : "Options";
    public static string KeptWords => Greek ? "Λέξεις που δεν αλλάζουν…" : "Words left alone…";
    public static string About => Greek ? "Σχετικά…" : "About…";
    public static string Exit => Greek ? "Έξοδος" : "Exit";

    public static string WelcomeTitle => Greek ? "Το Greek AI Flow τρέχει" : "Greek AI Flow is running";
    public static string Welcome => Greek
        ? "Γράψτε κανονικά: λέξεις στη λάθος γλώσσα διορθώνονται μόλις τελειώσουν. Κλικ στο α για παύση, δεξί κλικ για επιλογές."
        : "Just type: words in the wrong keyboard language are fixed as soon as they end. Click the α to pause, right-click for options.";
    public static string NoGreekTitle => Greek ? "Δεν βρέθηκε ελληνικό πληκτρολόγιο" : "No Greek keyboard found";
    public static string NoGreek => Greek
        ? "Προσθέστε τα Ελληνικά στις Ρυθμίσεις › Ώρα και γλώσσα › Γλώσσα, για να αλλάζει μόνο του το πληκτρολόγιο."
        : "Add Greek in Settings › Time & language › Language, so the keyboard can switch by itself.";
    public static string Paused => Greek ? "Σε παύση. Ctrl+Alt+G ή κλικ στο α για συνέχεια." : "Paused. Ctrl+Alt+G or click the α to resume.";
    public static string Resumed => Greek ? "Ενεργό ξανά." : "On again.";

    public static string AboutText(string version) => Greek
        ? $"Greek AI Flow {version}\n\nΔιορθώνει ό,τι γράφετε στη λάθος γλώσσα πληκτρολογίου, και προαιρετικά την ορθογραφία, με ένα μικρό μοντέλο τεχνητής νοημοσύνης που τρέχει στον υπολογιστή σας. Χωρίς internet.\n\nhttps://github.com/Joji228/GreekAIFlow"
        : $"Greek AI Flow {version}\n\nFixes what you type in the wrong keyboard language, and optionally Greek spelling, with a tiny AI model that runs on your own computer. No internet needed.\n\nhttps://github.com/Joji228/GreekAIFlow";
    public static string ModelError(string reason) => Greek ? $"Δεν φορτώθηκε το μοντέλο.\n\n{reason}" : $"Could not load the model.\n\n{reason}";
    public static string HookError => Greek
        ? "Τα Windows δεν επέτρεψαν στο Greek AI Flow να βλέπει το πληκτρολόγιο."
        : "Windows did not let Greek AI Flow watch the keyboard.";
}
