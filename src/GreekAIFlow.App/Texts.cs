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
        ? ["Αρχική", "Πληκτρολόγηση", "Μοντέλα", "Εξαιρέσεις", "Σχετικά", "Ανάπτυξη"]
        : ["Home", "Typing", "Models", "Exceptions", "About", "Developer"];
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
    public static string SpellerDesc => T(
        "A second model, trained only on Greek spelling. In tests it put the accents on 94% of words typed without them and fixed 79% of spelling mistakes (without it: 81% and 74%).",
        "Ένα δεύτερο μοντέλο, μόνο για την ελληνική ορθογραφία. Στις δοκιμές έβαλε τόνο στο 94% των λέξεων χωρίς τόνους και διόρθωσε το 79% των ορθογραφικών λαθών (χωρίς αυτό: 81% και 74%).");
    public static string SpellerUpdateReady(string name) => T(
        $"{name} is ready: trained longer, it fixes more spelling mistakes and changes correct Greek less often. The model you have keeps working until then.",
        $"Το {name} είναι έτοιμο: εκπαιδεύτηκε περισσότερο, διορθώνει περισσότερα λάθη και αλλάζει λιγότερο το σωστό κείμενο. Το μοντέλο που έχετε δουλεύει ως τότε.");
    public static string SpellerUpdating(string name) => T(
        $"Getting {name}, the improved version. The model you have keeps working meanwhile.",
        $"Λήψη του {name}, της βελτιωμένης έκδοσης. Το μοντέλο που έχετε δουλεύει στο μεταξύ.");
    public static string UpdateSize(long bytes) => T($"Update · {MB(bytes)} MB", $"Ενημέρωση · {MB(bytes)} MB");
    public static string SpellerUpdateFailed(string name) => T(
        $"Getting {name}, the improved version, failed (no internet?). The model you have keeps working; Update tries again.",
        $"Η λήψη του {name}, της βελτιωμένης έκδοσης, απέτυχε (χωρίς internet;). Το μοντέλο που έχετε δουλεύει· η Ενημέρωση ξαναδοκιμάζει.");
    public static string Cc1SpellDesc => T("Not used while CC1 is in use: CC1 does the spelling, accents and typos by itself, with spelling always on.",
        "Δεν χρησιμοποιείται όσο είναι σε χρήση το CC1: το CC1 κάνει μόνο του ορθογραφία, τόνους και τυπογραφικά, με την ορθογραφία πάντα ενεργή.");
    public static string TagUpdate => T("Update", "Ενημέρωση");
    public static string Cc2SpellDesc => T(
        "Also fixes typos. In tests: 43% of typos fixed (today's model: 15%), but 15 of 1,000 correct sentences changed (today's: 7).",
        "Διορθώνει και τυπογραφικά. Στις δοκιμές: 43% των τυπογραφικών (το σημερινό: 15%), αλλά άλλαξε 15 στις 1.000 σωστές προτάσεις (το σημερινό: 7).");
    public static string TileModelSubSpeller => T("with the spellcheck model, offline", "με το μοντέλο ορθογραφίας, χωρίς internet");
    public static string SpellNote => T(
        "A word starting with a capital in mid-sentence is taken for a name, so it needs more evidence before it changes.",
        "Μια λέξη με κεφαλαίο στη μέση της πρότασης θεωρείται όνομα, οπότε θέλει περισσότερα στοιχεία για να αλλάξει.");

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
    public static string BlockedTitle(string model) => T($"Paused while you test {model}", $"Σε παύση όσο δοκιμάζετε το {model}");
    public static string BlockedSpeller(string speller) => T($"It does the spelling for now, so {speller} is not used.",
        $"Κάνει αυτό την ορθογραφία, οπότε το {speller} δεν χρησιμοποιείται.");
    public static string BlockedKeyboard => T("It does the keyboard by itself, so these models wait until you turn it off.",
        "Διαβάζει μόνο του το πληκτρολόγιο, οπότε αυτά τα μοντέλα περιμένουν μέχρι να το κλείσετε.");
    public static string BlockedSpellingCc1 => T("It does the spelling too, always on, so the spellcheck model is not used.",
        "Κάνει και την ορθογραφία, πάντα ενεργή, οπότε το μοντέλο ορθογραφίας δεν χρησιμοποιείται.");
    public static string OpenDeveloper => T("Developer tab", "Ανάπτυξη");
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
    public static string TagSlow => T("Slower", "Πιο αργό");
    public static string TagOld => T("Previous", "Προηγούμενο");
    public static string TagOwn => T("Your file", "Δικό σας");
    private static string MB(long bytes) => (bytes / 1e6).ToString("0", Culture);
    public static string ModelLine(ModelInfo m) => m.Tested
        ? T($"Mixed text {m.Mixed:0}% · spelling {m.Spelling:0}% · {m.Ms:0} ms a word · {MB(m.Bytes)} MB",
            $"Μικτό {m.Mixed:0}% · ορθογραφία {m.Spelling:0}% · {m.Ms:0} ms/λέξη · {MB(m.Bytes)} MB")
        : T($"Added by you · {MB(m.Bytes)} MB · not tested", $"Το προσθέσατε εσείς · {MB(m.Bytes)} MB · χωρίς δοκιμές");
    public static string ModelsHint => T("Mixed text: Greek and English in one sentence, fixed. Spelling: mistakes fixed with spelling on. Same 500 sentences each.",
        "Μικτό κείμενο: ελληνικά και αγγλικά στην ίδια πρόταση, διορθώθηκαν. Ορθογραφία: λάθη που διορθώθηκαν με την ορθογραφία ενεργή. Ίδιες 500 προτάσεις στο καθένα.");
    public static string UseModel => T("Use", "Χρήση");
    public static string Loading => T("Loading…", "Φόρτωση…");
    public static string DownloadSize(long bytes) => T($"Download · {MB(bytes)} MB", $"Λήψη · {MB(bytes)} MB");
    public static string TryAgain => T("Download failed · try again", "Η λήψη απέτυχε · ξανά");
    public static string Delete => T("Delete", "Διαγραφή");
    public static string KeepOneTitle => T("Keep only the model in use?", "Να μείνει μόνο το μοντέλο σε χρήση;");
    public static string KeepOneBody(IEnumerable<string> names, string current) =>
        T($"This deletes {string.Join(", ", names)} from this PC. {current} stays. Models from the list can be downloaded again any time.",
          $"Διαγράφονται από τον υπολογιστή: {string.Join(", ", names)}. Το {current} μένει. Τα μοντέλα της λίστας κατεβαίνουν ξανά όποτε θέλετε.");
    public static string DeleteTitle(string name) => T($"Delete {name}?", $"Διαγραφή του {name};");
    public static string DeleteOwnBody => T("You added this file yourself, so the app cannot download it again.",
        "Αυτό το αρχείο το προσθέσατε εσείς, οπότε η εφαρμογή δεν μπορεί να το κατεβάσει ξανά.");

    // ------------------------------------------------------------------ στʹ developer

    public static string DevTitle => T("Developer", "Ανάπτυξη");
    public static string DevSub => T("Test models and experiments. They can make more mistakes than the normal ones.",
        "Δοκιμαστικά μοντέλα και πειράματα. Μπορεί να κάνουν περισσότερα λάθη από τα κανονικά.");
    public static string DevFeatures => T("Developer features", "Λειτουργίες προγραμματιστή");
    public static string DevFeaturesDesc => T("Turn on to download and try test models. Turning it off goes back to the normal models.",
        "Ενεργοποιήστε για να κατεβάσετε και να δοκιμάσετε μοντέλα. Όταν το κλείσετε, γυρίζει στα κανονικά.");
    public static string TestModels => T("Test models", "Δοκιμαστικά μοντέλα");
    public static string TagSpelling => T("Spelling", "Ορθογραφία");
    public static string TagAllInOne => T("All in one", "Όλα σε ένα");
    public static string Cc1Desc => T("One model for the keyboard, accents, spelling and typos. Slow: on an ordinary laptop it can miss words.",
        "Ένα μοντέλο για πληκτρολόγιο, τόνους, ορθογραφία και τυπογραφικά. Αργό: σε απλό laptop μπορεί να χάνει λέξεις.");
    public static string Experiments => T("Experiments", "Πειράματα");
    public static string TypoSearch => T("New typo search", "Νέα διόρθωση τυπογραφικών");
    public static string TypoSearchDesc => T("Looks for a missing, extra or wrong letter before the spelling model checks the word.",
        "Ψάχνει γράμμα που λείπει, περισσεύει ή είναι λάθος, πριν ελέγξει τη λέξη το μοντέλο ορθογραφίας.");
    public static string TypoSearchOff => T("Off while CC2 Spellcheck is on: it fixes typos by itself.",
        "Κλειστή όσο είναι ενεργό το CC2 Spellcheck: διορθώνει τα τυπογραφικά μόνο του.");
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
    public static string UpdateStatus(Updater.State s, string latest) => s switch
    {
        Updater.State.UpToDate => T("You have the latest version.", "Έχετε την τελευταία έκδοση."),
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
    public static string InspiredBy => T("Inspired by", "Έμπνευση");
    public static string InspiredValue => T("GreekReFlow, and GreekFlow by @Tsasa2002", "GreekReFlow, και GreekFlow του @Tsasa2002");
    public static string TheMark => T("The ρ", "Το ρ");
    public static string TheMarkValue => T("stands for ροή, flow. Colours of red-figure pottery.", "από τη λέξη ροή. Χρώματα ερυθρόμορφων αγγείων.");
    public static string YourSettings => T("Your settings", "Οι ρυθμίσεις σας");
    public static string Uninstall => T("Uninstall…", "Απεγκατάσταση…");
    public static string UninstallHint => T("Removes your settings and lists from this PC.", "Διαγράφει τις ρυθμίσεις και τις λίστες σας από τον υπολογιστή.");
    public static string UninstallTitle => T("Uninstall Greek AI Flow?", "Απεγκατάσταση του Greek AI Flow;");
    public static string UninstallBody(string exe) => T(
        $"This deletes your settings, the words left alone and the error log, stops it starting with Windows, and closes the app. Nothing else on your PC is touched.\n\n{exe} itself stays where it is: delete it, or run it again to start fresh from the welcome.",
        $"Διαγράφονται οι ρυθμίσεις, οι λέξεις που δεν αλλάζουν και το αρχείο σφαλμάτων, σταματά η εκκίνηση με τα Windows και η εφαρμογή κλείνει. Τίποτα άλλο στον υπολογιστή δεν αλλάζει.\n\nΤο {exe} μένει εκεί που είναι: διαγράψτε το, ή ανοίξτε το ξανά για να ξεκινήσετε από την αρχή.");
    public static string UninstallConfirm => T("Uninstall", "Απεγκατάσταση");
    public static string Cancel => T("Cancel", "Άκυρο");
    public static string RemovedTitle => T("Greek AI Flow is removed", "Το Greek AI Flow αφαιρέθηκε");
    public static string RemovedPartlyTitle => T("Mostly removed", "Αφαιρέθηκε σχεδόν πλήρως");
    public static string RemovedBody(string exe) => T(
        $"Nothing of it is left on this PC except {exe}. You can delete it now, or run it again to start from the welcome.",
        $"Δεν έμεινε τίποτα στον υπολογιστή εκτός από το {exe}. Μπορείτε να το διαγράψετε τώρα, ή να το ανοίξετε ξανά για να ξεκινήσετε από την αρχή.");
    public static string CloseApp => T("Close", "Κλείσιμο");

    // ------------------------------------------------------------------ welcome

    public static string[] WelcomeSteps => Greek ? ["Καλώς ήρθατε", "Πληκτρολόγια", "Επιλογές", "Δοκιμή"] : ["Welcome", "Keyboards", "Choices", "Try it"];
    public static string WelcomeTitle => T("Welcome to Greek AI Flow", "Καλώς ήρθατε στο Greek AI Flow");
    public static string WelcomeBody => T(
        "It fixes words typed in the wrong keyboard language as you type, with Epsilon 1.1, a tiny AI model that runs on your PC.",
        "Διορθώνει λέξεις γραμμένες στη λάθος γλώσσα πληκτρολογίου καθώς γράφετε, με το Epsilon 1.1, ένα μικροσκοπικό μοντέλο τεχνητής νοημοσύνης που τρέχει στον υπολογιστή σας.");
    public static (string Title, string Desc)[] WelcomePoints =>
    [
        (T("Wrong keyboard? Keep typing.", "Λάθος πληκτρολόγιο; Συνεχίστε να γράφετε."),
         T("ηελλο becomes hello and kalhm;era becomes καλημέρα, as soon as the word ends.", "Το ηελλο γίνεται hello και το kalhm;era γίνεται καλημέρα, μόλις τελειώσει η λέξη.")),
        (T("Greek spelling, if you want it.", "Ελληνική ορθογραφία, αν τη θέλετε."),
         T("Missing accents and common misspellings, fixed from the sentence around them.", "Τόνοι που λείπουν και συχνά λάθη, διορθωμένα από την πρόταση γύρω τους.")),
        (T("Private by design.", "Ιδιωτικό από τη φύση του."),
         T("Everything runs on this PC. Nothing you type is sent anywhere.", "Όλα τρέχουν σε αυτόν τον υπολογιστή. Τίποτα από όσα γράφετε δεν στέλνεται πουθενά.")),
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
