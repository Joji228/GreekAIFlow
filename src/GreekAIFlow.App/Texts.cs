using System.Globalization;

namespace GreekAIFlow.App;

/// <summary>Everything the app says, in Greek or English: the user's choice, or else the Windows language.</summary>
internal static class Texts
{
    public static readonly bool WindowsIsGreek = (Win32.GetUserDefaultUILanguage() & 0x3FF) == 0x08;
    public static bool Greek { get; private set; } = WindowsIsGreek;
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Greek ? "el-GR" : "en-US");

    /// <summary>"el" or "en" from the settings; anything else follows Windows.</summary>
    public static void Use(string language) => Greek = language switch { "el" => true, "en" => false, _ => WindowsIsGreek };

    private static string T(string en, string el) => Greek ? el : en;

    public static string Name => "Greek AI Flow";

    // ------------------------------------------------------------------ tray

    public static string TipOn => T("Greek AI Flow: on", "Greek AI Flow: ενεργό");
    public static string TipOff => T("Greek AI Flow: paused", "Greek AI Flow: σε παύση");
    public static string TipOffHere(string app) => T($"Greek AI Flow: off in {app}", $"Greek AI Flow: κλειστό στο {app}");
    public static string OpenWindow => T("Open Greek AI Flow", "Άνοιγμα του Greek AI Flow");
    public static string TurnOff => T("Pause", "Παύση");
    public static string TurnOn => T("Turn on", "Ενεργοποίηση");
    /// <summary>The pause shortcut as it is set now, such as "Ctrl+Alt+G".</summary>
    public static string Key => App.HotkeyName;
    public static string WithHotkey(string text) => text + "\t" + Key;
    public static string OffIn(string app) => T($"Keep off in {app}", $"Κλειστό στο {app}");
    public static string Options => T("Options", "Επιλογές");
    public static string KeptWords => T("Words left alone…", "Λέξεις που δεν αλλάζουν…");
    public static string Exit => T("Exit", "Έξοδος");

    public static string NoGreekTitle => T("No Greek keyboard found", "Δεν βρέθηκε ελληνικό πληκτρολόγιο");
    public static string NoGreek => T(
        "Add Greek in Settings › Time & language › Language, so the keyboard can switch by itself.",
        "Προσθέστε τα Ελληνικά στις Ρυθμίσεις › Ώρα και γλώσσα › Γλώσσα, για να αλλάζει μόνο του το πληκτρολόγιο.");
    public static string ModelError(string reason) => T($"Could not load the model.\n\n{reason}", $"Δεν φορτώθηκε το μοντέλο.\n\n{reason}");
    public static string HookError => T(
        "Windows did not let Greek AI Flow watch the keyboard.",
        "Τα Windows δεν επέτρεψαν στο Greek AI Flow να βλέπει το πληκτρολόγιο.");

    // ------------------------------------------------------------------ window: side bar

    public static string[] Pages => Greek
        ? ["Αρχική", "Πληκτρολόγηση", "Μοντέλα", "Εξαιρέσεις", "Υπαγόρευση", "Σχετικά", "Ανάπτυξη"]
        : ["Home", "Typing", "Models", "Exceptions", "Dictation", "About", "Developer"];
    public static string StatusOn => T("On", "Ενεργό");
    public static string StatusPaused => T("Paused", "Σε παύση");
    public static string StatusHint => T($"Click or {Key}", $"Κλικ ή {Key}");
    public static string StatusHintNoKey => T("Click to switch", "Κλικ για αλλαγή");
    public static string Soon => T("In a later version", "Σε επόμενη έκδοση");

    // ------------------------------------------------------------------ αʹ home

    public static string HomeOn => T("Type as usual.", "Γράψτε κανονικά.");
    public static string HomePaused => T("Taking a break.", "Σε παύση.");
    public static string HomeSub => T(
        "Words typed in the wrong keyboard language are fixed as soon as they end.",
        "Λέξεις γραμμένες στη λάθος γλώσσα πληκτρολογίου διορθώνονται μόλις τελειώσουν.");
    public static string MainOn => T("Fixing as you type", "Διορθώνει καθώς γράφετε");
    public static string MainPaused => T("Paused: nothing is changed", "Σε παύση: δεν αλλάζει τίποτα");
    public static string MainHint => T($"{Key} pauses it, or Pause in the menu of the ρ by the clock.", $"Το {Key} το σταματά, ή η Παύση στο μενού του ρ δίπλα στο ρολόι.");
    public static string MainHintNoKey => T("Pause it from the menu of the ρ by the clock (right-click).", "Σταματά από το μενού του ρ δίπλα στο ρολόι (δεξί κλικ).");
    public static string KeptOffIn(string app) => T($"Kept off in {app}, the app you are typing in.", $"Κλειστό στο {app}, όπου γράφετε τώρα.");
    public static string TileFixed => T("Words fixed", "Διορθώσεις");
    public static string TileFixedSub(long n) => T($"{n.ToString("#,0", Culture)} this session", $"{n.ToString("#,0", Culture)} σε αυτή τη συνεδρία");
    public static string TileSpeed => T("Speed", "Ταχύτητα");
    public static string TileSpeedSub => T("per key, on your CPU", "ανά πλήκτρο, τοπικά");
    public static string TileModel => T("Model", "Μοντέλο");
    public static string TileModelSub(long parameters) => T($"{Millions(parameters)} parameters, offline", $"{Millions(parameters)} παράμετροι, χωρίς internet");
    public static string Millions(long n) => (n / 1e6).ToString("0.0", Culture) + (Greek ? " εκ." : "M");
    public static string TryTitle => T("Try it", "Δοκιμάστε το");
    public static string TryHint => T(
        "With the English keyboard on, type “ua se p;arv thl;efvno” and it turns into Greek. With the Greek one, “hello” stays English.",
        "Με το αγγλικό πληκτρολόγιο, γράψτε «ua se p;arv thl;efvno» και γίνεται ελληνικά. Με το ελληνικό, το «hello» μένει αγγλικό.");
    public static string TryCue => T("Type here…", "Γράψτε εδώ…");
    public static string TrayTips => T(
        "In the tray: double-click the ρ for this window · right-click it for the menu.",
        "Στη γραμμή εργασιών: διπλό κλικ στο ρ για αυτό το παράθυρο · δεξί κλικ για το μενού.");

    // ------------------------------------------------------------------ βʹ typing

    public static string TypingTitle => T("Typing", "Πληκτρολόγηση");
    public static string TypingSub => T("How the keyboard fixes behave.", "Πώς δουλεύουν οι διορθώσεις πληκτρολογίου.");
    public static string SwitchKeyboard => T("Switch the keyboard after a fix", "Αλλαγή πληκτρολογίου μετά τη διόρθωση");
    public static string SwitchKeyboardDesc => T("The next words then come out right without a fix.", "Έτσι οι επόμενες λέξεις βγαίνουν σωστές χωρίς διόρθωση.");
    public static string DoubleShift => T("Shift twice swaps the last word", "Δύο φορές Shift αλλάζει την τελευταία λέξη");
    public static string DoubleShiftDesc => T("Retypes the word you just wrote in the other language.", "Ξαναγράφει την τελευταία λέξη στην άλλη γλώσσα.");
    public static string Hotkey => T("Shortcut to pause and resume", "Συντόμευση για παύση και συνέχεια");
    public static string HotkeyMenu => T("Shortcut to pause", "Συντόμευση για παύση") + "\t" + Key;
    public static string HotkeyDesc => T("Works from any app. Click the keys to change them.", "Λειτουργεί από κάθε εφαρμογή. Κλικ στα πλήκτρα για αλλαγή.");
    public static string HotkeyOffDesc => T("Off: only the ρ pauses it. Click the keys to choose new ones.", "Κλειστή: μόνο το ρ κάνει παύση. Κλικ στα πλήκτρα για νέα.");
    public static string HotkeyRecording => T("Press the new shortcut, with Ctrl, Alt or Win. Esc cancels.", "Πατήστε τη νέα συντόμευση, με Ctrl, Alt ή Win. Το Esc ακυρώνει.");
    public static string HotkeyPress => T("Press keys…", "Πατήστε…");
    public static string HotkeyNeedsModifier => T("Add Ctrl, Alt or Win, so it does not get in the way of typing.", "Προσθέστε Ctrl, Alt ή Win, για να μην μπλέκεται με το γράψιμο.");
    public static string HotkeyTaken(string name) => T($"{name} is taken by another app. Try another one.", $"Το {name} το έχει άλλη εφαρμογή. Δοκιμάστε άλλο.");
    public static string Startup => T("Start with Windows", "Εκκίνηση με τα Windows");
    public static string StartupDesc => T("Runs in the tray when you sign in.", "Ανοίγει στη γραμμή εργασιών όταν συνδέεστε.");
    public static string Sureness => T("How sure before fixing", "Πόσο σίγουρο πριν διορθώσει");
    public static string[] SurenessOptions => Greek ? ["Προσεκτικό", "Ισορροπημένο", "Τολμηρό"] : ["Careful", "Balanced", "Eager"];
    public static string[] SurenessDesc => Greek
        ?
        [
            "Αλλάζει μια λέξη μόνο όταν είναι πολύ σίγουρο. Στις δοκιμές δεν άγγιξε καμία σωστή ελληνική πρόταση, αλλά άφησε πιο συχνά μικρές ή ανάμεικτες λέξεις όπως γράφτηκαν.",
            "Η προεπιλογή, ρυθμισμένη στις δοκιμές: 99,6% των λάθος γραμμένων προτάσεων διορθώνονται και 99,8% των σωστών μένουν όπως είναι.",
            "Διορθώνει περισσότερες μικρές λέξεις και κείμενο που ανακατεύει ελληνικά με αγγλικά, αλλά αλλάζει λίγο πιο συχνά σωστά αγγλικά.",
        ]
        :
        [
            "Changes a word only when very sure. In tests it never touched a correct Greek sentence, but left more short or mixed words as typed.",
            "The default, tuned on tests: 99.6% of mistyped sentences are fixed and 99.8% of correct ones stay as they are.",
            "Fixes more short words and text that mixes Greek with English, but changes correct English a little more often.",
        ];
    public static string RememberUndone => T("Remember words you undo", "Απομνημόνευση λέξεων που αναιρείτε");
    public static string RememberUndoneDesc => T(
        "Backspace twice right after a fix brings back what you typed. With this on, that word is also added to Exceptions and never fixed again.",
        "Δύο φορές Backspace αμέσως μετά από διόρθωση φέρνει πίσω ό,τι γράψατε. Με αυτό ανοιχτό, η λέξη μπαίνει και στις Εξαιρέσεις και δεν αλλάζει ξανά.");

    // ------------------------------------------------------------------ γʹ spelling

    public static string Spelling => T("Fix Greek spelling and accents", "Διόρθωση ορθογραφίας και τόνων");
    public static string SpellingDesc => T("Each Greek word is checked once the next one is typed, or after a short pause.",
        "Κάθε ελληνική λέξη ελέγχεται μόλις γραφτεί η επόμενη ή μετά από μια μικρή παύση.");
    public static string SpellingShort => T("Missing accents and common misspellings in Greek.", "Τόνοι που λείπουν και συχνά ορθογραφικά λάθη.");
    // Under Greek spelling: one line for each spellcheck model, the typo search, and what each ⓘ says.
    public static string SpellerLine => T("Missing accents and spelling mistakes · 15 MB", "Τόνοι που λείπουν και ορθογραφικά λάθη · 15 MB");
    public static string Speller2Line => T("Accents, spelling and many typos · 16 MB", "Τόνοι, ορθογραφία και πολλά τυπογραφικά · 16 MB");
    public static string TypoFix => T("Fix typos", "Διόρθωση τυπογραφικών");

    // The pop-up for a newer model (Models.Offer).
    public static string NewerModelTitle => T("A newer model is ready", "Υπάρχει νεότερο μοντέλο");
    public static string NewerModelToast(string better, string old) => T($"{better} can replace {old}. Click to see it.",
        $"Το {better} μπορεί να αντικαταστήσει το {old}. Κάντε κλικ για να το δείτε.");
    public static string NewerModelBody(string better, string old, string why) => T($"{better} replaces {old}. {why}\n\nOnce it has downloaded, {old} is deleted.",
        $"Το {better} αντικαθιστά το {old}. {why}\n\nΜόλις κατέβει, το {old} διαγράφεται.");
    public static string Speller2Why => T("It also fixes typos: a wrong, missing, extra or swapped letter.",
        "Διορθώνει και τυπογραφικά: λάθος, ξεχασμένο, περιττό ή ανάποδο γράμμα.");
    public static string KeepOld => T("Keep the old one", "Κρατάω το παλιό");
    public static string TypoFixDesc => T("A wrong, missing, extra or swapped letter.", "Λάθος, χαμένο, περιττό ή μετατοπισμένο γράμμα.");
    public static string InfoKeyboard => T(
        "Reads what you type and fixes words typed with the wrong keyboard language. Spelling has its own models, below.",
        "Διαβάζει όσα γράφετε και διορθώνει λέξεις γραμμένες με λάθος γλώσσα πληκτρολογίου. Η ορθογραφία έχει δικά της μοντέλα, πιο κάτω.");
    public static string InfoSpelling => T(
        "Each Greek word is checked once the next one is typed, or after a short pause. A word starting with a capital in mid-sentence is taken for a name, so it needs more evidence before it changes.",
        "Κάθε ελληνική λέξη ελέγχεται μόλις γραφτεί η επόμενη ή μετά από μια μικρή παύση. Μια λέξη με κεφαλαίο στη μέση της πρότασης θεωρείται όνομα, οπότε θέλει περισσότερα στοιχεία για να αλλάξει.");
    public static string InfoSpeller => T(
        "Only for Greek spelling: missing accents and misspellings. In tests it fixed 14 of 100 typos.",
        "Μόνο για την ελληνική ορθογραφία: τόνοι και ορθογραφικά λάθη. Στις δοκιμές διόρθωσε 14 στα 100 τυπογραφικά.");
    public static string InfoSpeller2 => T(
        "The newer spelling model. About as good on accents and spelling, and it also fixes typos: 43 of 100 in tests (Epsilon 1.1 Spellcheck: 14). About 1 ms slower per word.",
        "Το νεότερο μοντέλο ορθογραφίας. Περίπου το ίδιο καλό σε τόνους και ορθογραφία, και διορθώνει και τυπογραφικά: 43 στα 100 στις δοκιμές (Epsilon 1.1 Spellcheck: 14). Περίπου 1 ms πιο αργό ανά λέξη.");
    public static string InfoTypoFix => T(
        "Looks for one slipped letter, and changes a word more readily when it is not in a list of Greek words. Typos fixed in tests: 58 of 100 with Epsilon 1.1 Spellcheck, 67 with Epsilon 2 Spellcheck (without it: 14 and 43). Takes about 2 ms longer a word, and changes a correct word slightly more often.",
        "Ψάχνει ένα λάθος γράμμα, και αλλάζει πιο εύκολα μια λέξη που δεν υπάρχει σε μια λίστα με ελληνικές λέξεις. Τυπογραφικά που διορθώθηκαν στις δοκιμές: 58 στα 100 με το Epsilon 1.1 Spellcheck, 67 με το Epsilon 2 Spellcheck (χωρίς αυτό: 14 και 43). Θέλει περίπου 2 ms ακόμα ανά λέξη και αλλάζει λίγο συχνότερα σωστή λέξη.");
    public static string SpellerUpdateReady(string name) => T(
        $"{name} is ready: it fixes more, with fewer mistakes.",
        $"Το {name} είναι έτοιμο: διορθώνει περισσότερα, με λιγότερα λάθη.");
    public static string SpellerUpdating(string name) => T(
        $"Getting {name}…",
        $"Λήψη του {name}…");
    public static string UpdateSize(long bytes) => T($"Update · {MB(bytes)} MB", $"Ενημέρωση · {MB(bytes)} MB");
    public static string SpellerUpdateFailed(string name) => T(
        $"The update failed (no internet?).",
        $"Η ενημέρωση απέτυχε (χωρίς internet;).");
    public static string TagUpdate => T("Update", "Ενημέρωση");
    public static string TileModelSubSpeller => T("with the spellcheck model, offline", "με το μοντέλο ορθογραφίας, χωρίς internet");

    // ------------------------------------------------------------------ δʹ exceptions

    public static string ExTitle => T("Exceptions", "Εξαιρέσεις");
    public static string ExSub => T("Where it stays off, and words it never changes.", "Πού μένει κλειστό, και λέξεις που δεν αλλάζει ποτέ.");
    public static string AppsCount(int n) => n switch
    {
        0 => T("Works in every app", "Λειτουργεί σε όλες τις εφαρμογές"),
        1 => T("Off in 1 app", "Κλειστό σε 1 εφαρμογή"),
        _ => T($"Off in {n} apps", $"Κλειστό σε {n} εφαρμογές"),
    };
    public static string AppsDesc => T(
        "It stays off while you type in these: a password manager, a game, a code editor. Right-click the ρ in any app for the same.",
        "Μένει κλειστό όσο γράφετε σε αυτές: διαχείριση κωδικών, παιχνίδια, επεξεργαστές κώδικα. Το ίδιο κάνει το δεξί κλικ στο ρ μέσα σε κάθε εφαρμογή.");
    public static string AddApp => T("+  Add app", "+  Προσθήκη");
    public static string PickerOpen => T("Open now", "Ανοιχτές τώρα");
    public static string PickerRecent => T("Typed in lately", "Γράψατε πρόσφατα");
    public static string PickerEmpty => T("No other apps are open. Open the app, then try again.", "Δεν είναι ανοιχτή άλλη εφαρμογή. Ανοίξτε την και ξαναδοκιμάστε.");
    public static string AndMore(int n) => T($"and {n} more", $"και {n} ακόμη");
    public static string WordCount(int n) => n switch
    {
        0 => T("No words left alone yet", "Καμία λέξη ακόμη"),
        1 => T("1 word left alone", "1 λέξη που δεν αλλάζει"),
        _ => T($"{n} words left alone", $"{n} λέξεις που δεν αλλάζουν"),
    };
    public static string WordsDesc(bool remember) => remember
        ? T("Never changed, in any app: names, slang, Greeklish you mean. Words you undo are added too.",
            "Δεν αλλάζουν ποτέ, σε καμία εφαρμογή: ονόματα, αργκό, greeklish που τα θέλετε έτσι. Μπαίνουν και όσες αναιρείτε.")
        : T("Never changed, in any app: names, slang, Greeklish you mean. To add the words you undo too, turn that on in Typing.",
            "Δεν αλλάζουν ποτέ, σε καμία εφαρμογή: ονόματα, αργκό, greeklish που τα θέλετε έτσι. Για να μπαίνουν και όσες αναιρείτε, ενεργοποιήστε το στην Πληκτρολόγηση.");
    public static string WordCue => T("Type a word to leave alone…", "Γράψτε μια λέξη που δεν θα αλλάζει…");
    public static string AddWord => T("Add", "Προσθήκη");
    public static string EditAsText => T("Edit as text…", "Ως κείμενο…");

    // ------------------------------------------------------------------ εʹ models

    public static string ModelsTitle => T("Models", "Μοντέλα");
    public static string ModelsSub => T("One model switches the keyboard, another checks Greek spelling.",
        "Ένα μοντέλο αλλάζει το πληκτρολόγιο, ένα άλλο ελέγχει την ορθογραφία.");
    public static string KeyboardModel => T("Keyboard model", "Μοντέλο πληκτρολογίου");
    public static string SpellingSection => T("Greek spelling", "Ελληνική ορθογραφία");
    public static string InUse => T("In use", "Σε χρήση");
    public static string LoadingModel(string name) => T($"Loading {name}…", $"Φόρτωση: {name}…");
    public static string ModelLoaded(long ms, double keyMs) => double.IsNaN(keyMs)
        ? T($"Loaded in {ms} ms", $"Φορτώθηκε σε {ms} ms")
        : T($"Loaded in {ms} ms · {keyMs:0.0} ms per key", $"Φόρτωση {ms} ms · {keyMs.ToString("0.0", Culture)} ms ανά πλήκτρο");
    public static string ModelFailed(string reason) => T($"That model could not be used: {reason}", $"Αυτό το μοντέλο δεν μπόρεσε να χρησιμοποιηθεί: {reason}");
    public static string KeepOnly => T("Keep only the one in use", "Μόνο αυτό σε χρήση");
    public static string OpenFolder => T("Open folder", "Φάκελος");
    public static string TagBuiltIn => T("Built in", "Ενσωματωμένο");
    public static string TagRecommended => T("Recommended", "Προτείνεται");
    public static string TagOld => T("Previous", "Προηγούμενο");
    public static string TagNew => T("New", "Νέο");
    public static string TagOwn => T("Your file", "Δικό σας");
    private static string MB(long bytes) => (bytes / 1e6).ToString("0", Culture);
    public static string ModelLine(ModelInfo m) => m.Tested
        ? T($"Mixed text {m.Mixed:0}% · spelling {m.Spelling:0}% · {m.Ms:0} ms a word · {MB(m.Bytes)} MB",
            $"Μικτό {m.Mixed:0}% · ορθογραφία {m.Spelling:0}% · {m.Ms:0} ms/λέξη · {MB(m.Bytes)} MB")
        : T($"Added by you · {MB(m.Bytes)} MB · not tested", $"Το προσθέσατε εσείς · {MB(m.Bytes)} MB · χωρίς δοκιμές");
    public static string NoSpeller => T("No spelling model", "Χωρίς μοντέλο ορθογραφίας");
    public static string NoSpellerLine => T("The keyboard model checks spelling by itself. It fixes less.", "Ελέγχει μόνο του το μοντέλο πληκτρολογίου. Διορθώνει λιγότερα.");
    public static string DownloadingModel(string name, int percent) => T($"Downloading {name} · {percent}%", $"Λήψη του {name} · {percent}%");
    public static string DownloadFailedFor(string name) => T($"{name}: the download failed (no internet?).", $"{name}: η λήψη απέτυχε (χωρίς internet;).");
    public static string Retry => T("Try again", "Ξανά");
    public static string Loading => T("Loading…", "Φόρτωση…");
    public static string DownloadSize(long bytes) => T($"Download · {MB(bytes)} MB", $"Λήψη · {MB(bytes)} MB");
    public static string Delete => T("Delete", "Διαγραφή");
    public static string KeepOneTitle => T("Keep only the model in use?", "Να μείνει μόνο το μοντέλο σε χρήση;");
    public static string KeepOneBody(IEnumerable<string> names, string current) =>
        T($"This deletes {string.Join(", ", names)} from this PC. {current} stays. Models from the list can be downloaded again any time.",
          $"Διαγράφονται από τον υπολογιστή: {string.Join(", ", names)}. Το {current} μένει. Τα μοντέλα της λίστας κατεβαίνουν ξανά όποτε θέλετε.");
    public static string DeleteTitle(string name) => T($"Delete {name}?", $"Διαγραφή του {name};");
    public static string DeleteOwnBody => T("You added this file yourself, so the app cannot download it again.",
        "Αυτό το αρχείο το προσθέσατε εσείς, οπότε η εφαρμογή δεν μπορεί να το κατεβάσει ξανά.");

    // ------------------------------------------------------------------ εʹ voicetype

    public static string VoiceTitle => T("Dictation", "Υπαγόρευση");
    public static string VoiceSub => T("Voice typing: you speak, it writes.", "Φωνητική πληκτρολόγηση: εσείς μιλάτε, η εφαρμογή γράφει.");
    /// <summary>The key to hold, as it stands in a sentence: "left Alt", "αριστερό Alt" (in Greek after "το").</summary>
    public static string VoiceKey => App.Settings.VoiceMods != 0 ? Shortcut.Name(App.Settings.VoiceMods, App.Settings.VoiceKey)
        : App.Settings.VoiceKey switch
    {
        0xA4 => T("left Alt", "αριστερό Alt"),
        0xA3 => T("right Ctrl", "δεξί Ctrl"),
        0x14 => "Caps Lock",
        0x5D => T("the menu key", "πλήκτρο μενού"),
        uint vk => Shortcut.Name(0, vk),
    };
    public static string VoiceKeyTitle => T("Key to hold", "Πλήκτρο που κρατάω");
    public static string VoiceKeyDesc => T("Click it to choose another key or combination.", "Κάντε κλικ για άλλο πλήκτρο ή συνδυασμό.");
    public static string VoiceKeyRecording => T("Press the key or the combination once. Esc keeps the old one.", "Πατήστε μία φορά το πλήκτρο ή τον συνδυασμό. Με Esc μένει το παλιό.");
    public static string VoiceKeyRefused(string? combination, bool rightAlt) => combination != null
        ? T($"{combination} is needed for something else. Try Ctrl+Win, Ctrl+Space or F8.", $"Το {combination} χρειάζεται για άλλη δουλειά. Δοκιμάστε Ctrl+Win, Ctrl+Space ή F8.")
        : rightAlt
        ? T("Right Alt also writes characters such as €. Try right Ctrl, Ctrl+Win or F8.", "Το δεξί Alt γράφει και χαρακτήρες όπως το €. Δοκιμάστε δεξί Ctrl, Ctrl+Win ή F8.")
        : T("You need that key for typing. Try left Alt, Ctrl+Win or F8.", "Αυτό το χρειάζεστε για να γράφετε. Δοκιμάστε αριστερό Alt, Ctrl+Win ή F8.");
    public static string VoiceKeyIsPause(string name) => T($"{name} pauses the app. Try another one.", $"Το {name} κάνει παύση στην εφαρμογή. Δοκιμάστε άλλο.");
    public static string HotkeyIsVoice(string name) => T($"{name} is the dictation key. Try another one.", $"Το {name} είναι το πλήκτρο της υπαγόρευσης. Δοκιμάστε άλλο.");
    public static string VoiceMenu => T("Dictation: type with your voice", "Υπαγόρευση: γράψιμο με τη φωνή");
    public static string VoiceCopy => T("Copy the last thing I said", "Αντιγραφή όσων είπα τελευταία");
    public static string VoiceOfferTitle => T("Talk instead of typing", "Μιλήστε αντί να πληκτρολογείτε");
    public static string VoiceOffer => T(
        "This is optional. To understand speech, the app first downloads its speech models, once. If you skip it, everything else works as before.",
        "Είναι προαιρετικό. Για να καταλαβαίνει όσα λέτε, η εφαρμογή κατεβάζει μία φορά τα μοντέλα ομιλίας. Αν δεν το θέλετε, όλα τα άλλα δουλεύουν όπως πριν.");
    public static string[] VoicePoints => Greek
        ? ["Κρατάτε ένα πλήκτρο όσο μιλάτε: το αριστερό Alt ή όποιο διαλέξετε.",
           "Γράφει σε όποιο πρόγραμμα έχετε ανοιχτό, εκεί που είναι ο δρομέας.",
           "Καταλαβαίνει ελληνικά και αγγλικά, και τα δύο στην ίδια πρόταση.",
           "Η φωνή σας μένει σε αυτόν τον υπολογιστή. Δεν στέλνεται πουθενά.",
           "Το κλείνετε όποτε θέλετε. Ανοιχτό πιάνει περίπου 150 MB μνήμης."]
        : ["You hold a key while you talk: left Alt, or one you choose.",
           "It writes in whatever program you are using, where the cursor is.",
           "It understands Greek and English, also both in one sentence.",
           "Your voice stays on this PC. It is sent nowhere.",
           "Switch it off whenever you like. While on, it uses about 150 MB of memory."];
    public static string VoiceDownload(long bytes) => T($"Download the speech models · {MB(bytes)} MB", $"Λήψη των μοντέλων ομιλίας · {MB(bytes)} MB");
    public static string VoiceDownloadFailed => T("The download failed (no internet?).", "Η λήψη απέτυχε (χωρίς internet;).");
    public static string VoiceSwitch => T("Type with my voice", "Γράφω με τη φωνή μου");
    public static string VoiceState(Voice.State state) => state switch
    {
        Voice.State.Loading => Loading,
        Voice.State.Ready => T($"On. Hold {VoiceKey} while you talk. Esc cancels.",
            $"Ανοιχτό. Κρατήστε το {VoiceKey} όσο μιλάτε. Με Esc ακυρώνετε."),
        Voice.State.Failed => T($"It could not start: {Voice.Error}", $"Δεν ξεκίνησε: {Voice.Error}"),
        _ => T("Off. Nothing of it runs or uses memory.", "Κλειστό. Δεν τρέχει τίποτα και δεν πιάνει μνήμη."),
    };
    public static string VoiceDouble => T("Double-tap to talk without holding", "Διπλό πάτημα, για να μην το κρατάω");
    public static string VoiceDoubleDesc => T("Tap the key twice to start and once to stop. Good for longer texts.", "Πατήστε το δύο φορές για αρχή και μία για τέλος. Βολεύει στα μεγάλα κείμενα.");
    public static string VoiceLive => T("Show the words as I speak", "Να φαίνονται οι λέξεις όσο μιλάω");
    public static string VoiceLiveDesc => T("Off: the text is written all at once, at the end.", "Αν το κλείσετε, το κείμενο γράφεται όλο μαζί στο τέλος.");
    public static string VoiceSound => T("Play a sound when I press and let go", "Ήχος όταν πατάω και αφήνω το πλήκτρο");
    public static string VoiceLanguage => T("I speak", "Μιλάω στα");
    public static string[] VoiceLanguages => Greek ? ["Ελληνικά και αγγλικά", "Ελληνικά", "Αγγλικά"] : ["Greek and English", "Greek", "English"];
    public static string VoiceTry => T("Try it here", "Δοκιμάστε το εδώ");
    public static string VoiceTryOff => T("First switch on “Type with my voice”.", "Ανοίξτε πρώτα το «Γράφω με τη φωνή μου».");
    public static string VoiceModels(long bytes) => T($"TinyASR speech models (GPL-3.0) and Silero VAD (MIT) · {MB(bytes)} MB on disk", $"Μοντέλα ομιλίας TinyASR (GPL-3.0) και Silero VAD (MIT) · {MB(bytes)} MB στον δίσκο");
    public static string VoiceFiles(long bytes) => T($"Speech models · {MB(bytes)} MB", $"Μοντέλα ομιλίας · {MB(bytes)} MB");
    public static string VoiceFilesCredit => T("TinyASR (GPL-3.0) and Silero VAD (MIT)", "TinyASR (GPL-3.0) και Silero VAD (MIT)");
    public static string VoiceDelete => T("Delete models", "Διαγραφή μοντέλων");
    public static string VoiceDeleteTitle => T("Delete the speech models?", "Διαγραφή των μοντέλων ομιλίας;");
    public static string VoiceDeleteBody => T($"Dictation switches off and {MB(Voice.DiskBytes)} MB are freed. You can download them again any time from this page.", $"Η υπαγόρευση κλείνει και ελευθερώνονται {MB(Voice.DiskBytes)} MB. Μπορείτε να τα κατεβάσετε ξανά όποτε θέλετε, από αυτή τη σελίδα.");
    public static string VoiceNoMicTitle => T("The microphone did not open", "Δεν άνοιξε το μικρόφωνο");
    public static string VoiceSilentTitle => T("Nothing was heard", "Δεν ακούστηκε τίποτα");
    public static string VoiceNoMic => T("Check that a microphone is connected and not muted, and that Windows allows apps to use it: Settings › Privacy & security › Microphone.",
        "Δείτε αν υπάρχει μικρόφωνο χωρίς σίγαση και αν τα Windows επιτρέπουν τη χρήση του: Ρυθμίσεις › Απόρρητο και ασφάλεια › Μικρόφωνο.");
    public static string VoiceMovedTitle => T("Your text stopped halfway", "Το κείμενο έμεινε στη μέση");
    public static string VoiceMoved => T("The cursor moved while you spoke. Delete the unfinished text, right-click the ρ by the clock, choose “Copy the last thing I said” and paste.",
        "Ο δρομέας άλλαξε θέση όσο μιλούσατε. Σβήστε το μισό κείμενο, κάντε δεξί κλικ στο ρ δίπλα στο ρολόι, πατήστε «Αντιγραφή όσων είπα τελευταία» και επικολλήστε.");

    // ------------------------------------------------------------------ ζʹ developer

    public static string DevTitle => T("Developer", "Ανάπτυξη");
    public static string DevNothing => T(
        "Nothing to test right now. Epsilon 2 Spellcheck and the typo search are on the Models page. New experiments will show up here, off until you switch them on, and hiding this tab switches them off.",
        "Δεν υπάρχει κάτι για δοκιμή τώρα. Το Epsilon 2 Spellcheck και η διόρθωση τυπογραφικών είναι στη σελίδα Μοντέλα. Νέα πειράματα θα εμφανίζονται εδώ, κλειστά μέχρι να τα ανοίξετε, και η απόκρυψη της καρτέλας τα κλείνει.");
    public static string DevSub => T("Test models and experiments. They can make more mistakes than the normal ones.",
        "Δοκιμαστικά μοντέλα και πειράματα. Μπορεί να κάνουν περισσότερα λάθη από τα κανονικά.");
    public static string HideDeveloper => T("Hide this tab", "Απόκρυψη καρτέλας");
    public static string HideDeveloperHint => T("To bring it back, click the version line on the About page 7 times.",
        "Για να ξαναφανεί, πατήστε 7 φορές τη γραμμή της έκδοσης στα Σχετικά.");

    // ------------------------------------------------------------------ εʹ about

    public static string VersionLine(string v) => T($"Version {v} · Windows 10 and 11", $"Έκδοση {v} · Windows 10 και 11");
    public static string DeveloperOn => T("A Developer tab was added on the left.", "Προστέθηκε αριστερά η καρτέλα Ανάπτυξη.");
    public static string ClicksLeft(int n, bool hide) => hide
        ? T(n == 1 ? "1 more click to hide the Developer tab" : $"{n} more clicks to hide the Developer tab",
            n == 1 ? "Άλλο 1 κλικ για απόκρυψη της καρτέλας Ανάπτυξη" : $"Άλλα {n} κλικ για απόκρυψη της καρτέλας Ανάπτυξη")
        : T(n == 1 ? "1 more click to show the Developer tab" : $"{n} more clicks to show the Developer tab",
            n == 1 ? "Άλλο 1 κλικ για την καρτέλα Ανάπτυξη" : $"Άλλα {n} κλικ για την καρτέλα Ανάπτυξη");
    public static string DeveloperOff => T("The Developer tab was removed.", "Η καρτέλα Ανάπτυξη αφαιρέθηκε.");
    public static string Tagline => T("Type in Greek or English. The keyboard catches up.", "Γράψτε ελληνικά ή αγγλικά. Το πληκτρολόγιο ακολουθεί.");
    public static string TaglineShort => T("Type in Greek or English.\nThe keyboard catches up.", "Γράψτε ελληνικά ή αγγλικά.\nΤο πληκτρολόγιο ακολουθεί.");
    public static string GitHubPage => T("GitHub page", "Στο GitHub");
    public static string Updates => T("Check for updates", "Έλεγχος για ενημερώσεις");
    public static string Checking => T("Checking…", "Έλεγχος…");
    public static string UpdateTo(string v) => T($"Update to {v}", $"Ενημέρωση σε {v}");
    public static string Downloading(int p) => T($"Downloading… {p}%", $"Λήψη… {p}%");
    public static string Restarting => T("Restarting…", "Επανεκκίνηση…");
    public static string UpToDate => T("You're up to date", "Είστε ενημερωμένοι");
    public static string UpdateStatus(Updater.State s, string latest) => s switch
    {
        Updater.State.Available => T($"Version {latest} is ready. Your settings stay as they are.", $"Η έκδοση {latest} είναι έτοιμη. Οι ρυθμίσεις σας μένουν ίδιες."),
        Updater.State.Failed => T("Could not reach GitHub. Check the connection and try again.", "Δεν ήταν δυνατή η σύνδεση με το GitHub. Ελέγξτε τη σύνδεση και ξαναδοκιμάστε."),
        Updater.State.Downloading or Updater.State.Restarting => T("It restarts by itself when ready.", "Θα κάνει επανεκκίνηση μόλις είναι έτοιμο."),
        _ => T("Checks by itself when it starts, after sleep, and daily at 10:00.", "Ελέγχει μόνο του στην εκκίνηση, μετά την αναστολή και κάθε μέρα στις 10:00."),
    };
    public static string UpdateReadyTitle(string v) => T($"Greek AI Flow {v} is ready", $"Το Greek AI Flow {v} είναι έτοιμο");
    public static string UpdateReadyBody => T("Click here to update. It takes a few seconds and keeps your settings.",
        "Κάντε κλικ εδώ για ενημέρωση. Παίρνει λίγα δευτερόλεπτα και κρατά τις ρυθμίσεις σας.");
    public static string UpdatedTitle(string v) => T($"Updated to {v}", $"Ενημερώθηκε σε {v}");
    public static string UpdatedBody => T("Greek AI Flow is running again, with your settings.", "Το Greek AI Flow τρέχει ξανά, με τις ρυθμίσεις σας.");
    public static string UpdateBadge => T("update ready", "νέα έκδοση");
    public static string Report => T("Report a problem", "Αναφορά προβλήματος");
    public static string MadeBy => T("Made by", "Δημιουργός");
    public static string TheMark => T("The ρ", "Το ρ");
    public static string TheMarkValue => T("stands for ροή, flow. Colours of red-figure pottery.", "από τη λέξη ροή. Χρώματα ερυθρόμορφων αγγείων.");
    public static string YourSettings => T("Your settings", "Οι ρυθμίσεις σας");
    public static string Uninstall => T("Uninstall…", "Απεγκατάσταση…");
    public static string UninstallInstalledHint => T("Removes the app, your settings and the models.",
        "Αφαιρεί την εφαρμογή, τις ρυθμίσεις και τα μοντέλα.");
    public static string InstallHere => T("Install…", "Εγκατάσταση…");
    public static string PortableHint => T("Portable copy. Install puts it in the Start menu.",
        "Φορητό αντίγραφο. Η εγκατάσταση το βάζει στο μενού Έναρξη.");
    public static string NoSetupYet => T("The latest release has no setup yet. It comes with the next version.",
        "Η τελευταία έκδοση δεν έχει ακόμα εγκατάσταση. Έρχεται με την επόμενη.");
    public static string SetupOpens => T("The setup opens when it has downloaded.", "Η εγκατάσταση ανοίγει μόλις κατέβει.");
    public static string UninstallTitle => T("Uninstall Greek AI Flow?", "Απεγκατάσταση του Greek AI Flow;");
    public static string UninstallBody(string exe) => T(
        $"This deletes your settings, word lists, downloaded models and the error log, stops it starting with Windows, and closes the app. Nothing else on your PC is touched.\n\n{exe} itself stays where it is: delete it, or run it again to start fresh from the welcome.",
        $"Διαγράφονται οι ρυθμίσεις, οι λίστες λέξεων, τα μοντέλα που κατεβάσατε και το αρχείο σφαλμάτων, σταματά η εκκίνηση με τα Windows και η εφαρμογή κλείνει. Τίποτα άλλο στον υπολογιστή δεν αλλάζει.\n\nΤο {exe} μένει εκεί που είναι: διαγράψτε το, ή ανοίξτε το ξανά για να ξεκινήσετε από την αρχή.");
    public static string UninstallConfirm => T("Uninstall", "Απεγκατάσταση");
    public static string Cancel => T("Cancel", "Άκυρο");
    public static string RemovedTitle => T("Greek AI Flow is removed", "Το Greek AI Flow αφαιρέθηκε");
    public static string RemovedPartlyTitle => T("Mostly removed", "Αφαιρέθηκε σχεδόν πλήρως");
    public static string RemovedBody(string exe) => T(
        $"Nothing of it is left on this PC except {exe}. You can delete it now, or run it again to start from the welcome.",
        $"Δεν έμεινε τίποτα στον υπολογιστή εκτός από το {exe}. Μπορείτε να το διαγράψετε τώρα, ή να το ανοίξετε ξανά για να ξεκινήσετε από την αρχή.");
    public static string CloseApp => T("Close", "Κλείσιμο");

    // ------------------------------------------------------------------ welcome

    public static string[] WelcomeSteps => Greek
        ? ["Καλώς ήρθατε", "Πληκτρολόγια", "Ορθογραφία", "Υπαγόρευση", "Επιλογές", "Δοκιμή"]
        : ["Welcome", "Keyboards", "Spelling", "Dictation", "Choices", "Try it"];
    public static string WelcomeTitle => T("Welcome to Greek AI Flow", "Καλώς ήρθατε στο Greek AI Flow");
    public static string WelcomeBody => T(
        "It fixes words typed in the wrong keyboard language as you type, with Epsilon 1.1 Keyboard, a tiny AI model that runs on your PC.",
        "Διορθώνει λέξεις γραμμένες στη λάθος γλώσσα πληκτρολογίου καθώς γράφετε, με το Epsilon 1.1 Keyboard, ένα μικροσκοπικό μοντέλο τεχνητής νοημοσύνης που τρέχει στον υπολογιστή σας.");
    public static (string Title, string Desc)[] WelcomePoints =>
    [
        (T("Wrong keyboard? Keep typing.", "Λάθος πληκτρολόγιο; Συνεχίστε να γράφετε."),
         T("ηελλο becomes hello and kalhm;era becomes καλημέρα, as soon as the word ends.", "Το ηελλο γίνεται hello και το kalhm;era γίνεται καλημέρα, μόλις τελειώσει η λέξη.")),
        (T("Spelling and dictation, if you want them.", "Ορθογραφία και υπαγόρευση, αν τις θέλετε."),
         T("Greek accents and typos fixed as you type, and typing with your voice. The next steps set them up.",
           "Τόνοι και τυπογραφικά διορθώνονται καθώς γράφετε, και μπορείτε να γράφετε με τη φωνή σας. Τα ρυθμίζετε στα επόμενα βήματα.")),
        (T("Private by design.", "Ιδιωτικό από τη φύση του."),
         T("Everything runs on this PC. Nothing you type or say is sent anywhere.", "Όλα τρέχουν σε αυτόν τον υπολογιστή. Τίποτα από όσα γράφετε ή λέτε δεν στέλνεται πουθενά.")),
    ];
    public static string KeyboardsTitle => T("Your keyboards", "Τα πληκτρολόγιά σας");
    public static string KeyboardsBody => T(
        "Greek AI Flow switches between your Greek and English keyboards, so both need to be added in Windows.",
        "Το Greek AI Flow αλλάζει ανάμεσα στο ελληνικό και το αγγλικό πληκτρολόγιο, οπότε πρέπει να υπάρχουν και τα δύο στα Windows.");
    public static string GreekKeyboard => T("Greek", "Ελληνικό");
    public static string EnglishKeyboard => T("English", "Αγγλικό");
    public static string Found => T("Found", "Βρέθηκε");
    public static string Missing => T("Not added yet", "Δεν έχει προστεθεί");
    public static string KeyboardsOk => T("All set: both keyboards are there.", "Όλα έτοιμα: υπάρχουν και τα δύο πληκτρολόγια.");
    public static string KeyboardsFix => T(
        "Add it in Settings › Time & language › Language & region, then check again.",
        "Προσθέστε το στις Ρυθμίσεις › Ώρα και γλώσσα › Γλώσσα και περιοχή και ελέγξτε ξανά.");
    public static string OpenLanguageSettings => T("Open language settings", "Ρυθμίσεις γλώσσας");
    public static string CheckAgain => T("Check again", "Έλεγχος ξανά");
    public static string SpellStepTitle => T("Spelling and accents", "Ορθογραφία και τόνοι");
    public static string SpellStepBody => T(
        "Optional. Fixes your Greek as you type: missing accents, misspellings and typos. It needs a small model, downloaded once.",
        "Προαιρετικό. Διορθώνει τα ελληνικά σας καθώς γράφετε: τόνους που λείπουν, ορθογραφικά και τυπογραφικά λάθη. Χρειάζεται ένα μικρό μοντέλο, που κατεβαίνει μία φορά.");
    public static (string Typed, string Fixed)[] SpellExamples => [("θελω ενα καφε", "θέλω ένα καφέ"), ("το σπτι μου", "το σπίτι μου")];
    public static string SpellGet(long bytes) => T($"Download and switch on · {MB(bytes)} MB", $"Λήψη και ενεργοποίηση · {MB(bytes)} MB");
    public static string DictStepBody => T(
        "Optional. Hold a key, talk, let go: your words are typed where the cursor is. Greek and English, also in one sentence. Your voice stays on this PC.",
        "Προαιρετικό. Κρατάτε ένα πλήκτρο, μιλάτε, το αφήνετε: τα λόγια σας γράφονται εκεί που είναι ο δρομέας. Ελληνικά και αγγλικά, και στην ίδια πρόταση. Η φωνή σας μένει σε αυτόν τον υπολογιστή.");
    public static string DictGet(long bytes) => T($"Download and switch on · {MB(bytes)} MB", $"Λήψη και ενεργοποίηση · {MB(bytes)} MB");
    public static string DictMemory => T("While it is on, it uses about 150 MB of memory.", "Όσο είναι ανοιχτή, πιάνει περίπου 150 MB μνήμης.");
    public static string KeepGoing => T("You can go on: it finishes by itself.", "Μπορείτε να συνεχίσετε: ολοκληρώνεται μόνο του.");
    public static string Skip => T("Skip", "Παράλειψη");
    public static string ChoicesTitle => T("A few choices", "Λίγες επιλογές");
    public static string ChoicesBody => T("You can change these any time: double-click the ρ by the clock.",
        "Μπορείτε να τις αλλάξετε όποτε θέλετε: διπλό κλικ στο ρ δίπλα στο ρολόι.");
    public static string FindItTitle => T("Where to find it", "Πού θα το βρείτε");
    public static (string What, string Does)[] TrayActions =>
    [
        (T("Double-click", "Διπλό κλικ"), T("this window", "αυτό το παράθυρο")),
        (T("Right-click", "Δεξί κλικ"), T("the menu", "το μενού")),
        .. App.Settings.Hotkey ? [(Key, T("pause or resume, from anywhere", "παύση ή συνέχεια, από παντού"))] : Array.Empty<(string, string)>(),
    ];
    public static string Back => T("Back", "Πίσω");
    public static string Next => T("Next", "Επόμενο");
    public static string Finish => T("Start typing", "Ξεκινήστε");
    public static string StepOf(int a, int b) => T($"{a} of {b}", $"{a} από {b}");
}
