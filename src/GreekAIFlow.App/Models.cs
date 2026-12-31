using System.Diagnostics;
using System.Security.Cryptography;

namespace GreekAIFlow.App;

/// <summary>One model the app can use: built in, one to download from the project's releases, or a file the user added.</summary>
internal sealed record ModelInfo(
    string Id,          // the file name in the models folder ("" for the one built into the exe)
    string Name,
    long Bytes,
    string Url,         // where to download it ("" when it is built in or the user's own)
    string Sha256,
    double Mixed, double Spelling, double SpellingOk, double Ms)   // test results; NaN when not tested
{
    public bool BuiltIn => Id.Length == 0;
    public bool Custom => Url.Length == 0 && !BuiltIn;
    public bool Tested => !double.IsNaN(Mixed);
}

/// <summary>
/// The models: the one built into the exe, the others published with the releases, and any .gafm the user puts in
/// the models folder (%LocalAppData%\GreekAIFlow\models). Downloads are checked against the SHA-256 written here,
/// and the model in use can be changed while the app runs.
/// </summary>
internal static class Models
{
    public const string BuiltInResource = "epsilon-1.1.gafm";
    private const string Release = "https://github.com/Joji228/GreekAIFlow/releases/download/v0.6.1/";
    private const string SpellRelease = "https://github.com/Joji228/GreekAIFlow/releases/download/v0.6.5/";
    private const string Spell2Release = "https://github.com/Joji228/GreekAIFlow/releases/download/v0.6.14/";

    public static string Folder => Settings.TestHome is { } home ? Path.Combine(home, "models") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GreekAIFlow", "models");

    // Test results: the same 500 sentences per test for every model, in the app's own engine; speed is the engine's
    // time per word on one core of a 2.1 GHz server CPU (a laptop core is usually about as fast or faster).
    public static readonly ModelInfo BuiltIn = new("", "Epsilon 1.1 Keyboard", 13_363_528, "", "",
        80.8, 75.6, 98.2, 2.8);

    public static readonly ModelInfo[] Catalog =
    [
        BuiltIn,
        new("epsilon-1.gafm", "Epsilon 1 Keyboard", 7_663_944, Release + "gru384.gafm",
            "8ab5f1733e94d41c7a15c81f57368927dfbb459d5ee7cb3a96983525e6f35538", 73.6, 63.2, 98.4, 1.8),
    ];

    /// <summary>
    /// The spellcheck model: a second model, used next to the keyboard model when spelling is on. It is not in the
    /// list of keyboard models; the Spelling page downloads, switches and deletes it.
    /// </summary>
    public static readonly ModelInfo Speller = new("epsilon-1.1-spellcheck.gafm", "Epsilon 1.1 Spellcheck", 14_973_771,
        SpellRelease + "epsilon-1.1-spellcheck.gafm", "c3fa07bd0fe568c25e9888cde09cd1685cded03aadeaa66f4488897cbb62ce9d",
        double.NaN, double.NaN, double.NaN, double.NaN);

    /// <summary>
    /// The first spellcheck model (v0.6.3 and v0.6.4). Still used where it is the one downloaded, until the app has
    /// fetched <see cref="Speller"/> in its place (by itself at start, or with Update on the Spelling page).
    /// </summary>
    public static readonly ModelInfo OldSpeller = new("epsilon-1-spellcheck.gafm", "Epsilon 1 Spellcheck", 14_973_771,
        "", "", double.NaN, double.NaN, double.NaN, double.NaN);

    /// <summary>
    /// The second spellcheck model offered next to <see cref="Speller"/>: it also fixes typos (missing, extra and wrong
    /// letters). The user picks one of the two under Greek spelling.
    /// </summary>
    public static readonly ModelInfo Speller2 = new("epsilon-2-spellcheck.gafm", "Epsilon 2 Spellcheck", 15_998_614,
        Spell2Release + "epsilon-2-spellcheck.gafm", "050e9c8012534c24fc7af0a6c2c094fc53cda5dbb254813417a6c57b7dfc0b57",
        double.NaN, double.NaN, double.NaN, double.NaN);
    /// <summary>How sure Epsilon 2 Spellcheck must be to change letters, and to only add an accent (as tested).</summary>
    public const double Speller2Sure = 0.85, Speller2AccentSure = 0.5;

    /// <summary>A model that takes an older one's place, and why someone would want that.</summary>
    public sealed record Newer(ModelInfo Old, ModelInfo New, Func<string> Why);

    /// <summary>
    /// Whoever has an old one of these in use is offered the new one with a pop-up: on Download it takes the old one's place
    /// and the old one is deleted. A new model is offered by adding its line here.
    /// </summary>
    private static readonly Newer[] NewerModels = [new(Speller, Speller2, () => Texts.Speller2Why)];

    /// <summary>The offer to make now, if any: not one already said no to, or accepted and on its way.</summary>
    public static Newer? Offer
    {
        get
        {
            if (_settings is not { } s) return null;
            foreach (Newer n in NewerModels)
            {
                // the old one in use; where the very first spellcheck model still stands in for Epsilon 1.1, that one
                ModelInfo? used = !IsSpeller(n.Old) ? Current
                    : !s.Spellcheck ? null
                    : n.Old == Speller && ActiveSpeller == OldSpeller ? OldSpeller : ActiveSpeller;
                if (used == null || used != n.Old && used != OldSpeller) continue;
                if (!Installed(n.New) && Progress(n.New) == null && _replacing?.New != n.New && !s.Declined.Contains(n.New.Id))
                    return n with { Old = used };
            }
            return null;
        }
    }

    private static bool IsSpeller(ModelInfo m) => m == Speller || m == Speller2 || m == OldSpeller;

    /// <summary>The offer accepted: once the new model is here and in use, the old one is deleted.</summary>
    private static Newer? _replacing;

    public static void Replace(Newer n)
    {
        _replacing = n;
        if (IsSpeller(n.New)) ChosenSpeller = n.New;
        else { Chosen = n.New; _wanted = n.New; }
        Download(n.New);
        Ui.Refresh();
    }

    /// <summary>The new model is in use: the one it replaces goes (a built-in one stays, it is part of the exe).</summary>
    private static void Replaced(ModelInfo m)
    {
        if (_replacing is not { } n || n.New != m) return;
        _replacing = null;
        // only the model is changed: whether spelling is fixed at all stays as the user has it
        if (IsSpeller(m)) App.Change(s => s.Spellcheck2 = m == Speller2);
        Delete(n.Old);
    }

    /// <summary>Files of models the app no longer offers: deleted from the models folder at start.</summary>
    private static readonly string[] Retired = ["epsilon-1.1-large.gafm", "epsilon-1.1-small.gafm", "cc1.gafm", "cc2-spellcheck.gafm"];

    /// <summary>The spellcheck model to use: the one picked, else the other one if only that is here, else none.</summary>
    public static ModelInfo? ActiveSpeller
    {
        get
        {
            ModelInfo? one = SpellerHere, two = Installed(Speller2) ? Speller2 : null;
            return _settings is { Spellcheck2: true } ? two ?? one : one ?? two;
        }
    }

    /// <summary>Epsilon 1.1 Spellcheck on this PC, else the first spellcheck model in its place, else none.</summary>
    public static ModelInfo? SpellerHere => Installed(Speller) ? Speller : File.Exists(PathOf(OldSpeller)) ? OldSpeller : null;
    /// <summary>Only the first spellcheck model is here: an improved one can be downloaded.</summary>
    public static bool SpellerOutdated => SpellerHere == OldSpeller;

    /// <summary>For the page check: draw the welcome as it is with a spellcheck model (true) or without (false).</summary>
    public static bool? PretendSpeller;
    public static bool SpellerReady => PretendSpeller ?? ActiveSpeller != null;

    /// <summary>The app's settings (the same object the app changes), for the choice of spellcheck model.</summary>
    private static Settings? _settings;

    /// <summary>For the page check, which draws the window without starting the app.</summary>
    public static void PreparePages(Settings settings) => _settings = settings;

    /// <summary>The model in use now.</summary>
    public static ModelInfo Current { get; private set; } = BuiltIn;
    /// <summary>The model being loaded, while a switch is under way.</summary>
    public static ModelInfo? Switching { get; private set; }
    /// <summary>The last switch or file that failed, to show why; cleared by the next action.</summary>
    public static string? Error { get; private set; }

    /// <summary>Download progress by model id (0–100).</summary>
    private static readonly Dictionary<string, int> Downloads = new();
    private static readonly HashSet<string> Failed = new();

    public static string PathOf(ModelInfo m) => Path.Combine(Folder, m.Id);
    public static bool Installed(ModelInfo m) => m.BuiltIn || File.Exists(PathOf(m));
    public static int? Progress(ModelInfo m) => Downloads.TryGetValue(m.Id, out int p) ? p : null;
    public static bool DownloadFailed(ModelInfo m) => Failed.Contains(m.Id);

    /// <summary>The catalog, then the user's own .gafm files in the models folder.</summary>
    public static List<ModelInfo> All()
    {
        var list = Catalog.ToList();
        try
        {
            if (Directory.Exists(Folder))
                foreach (string file in Directory.GetFiles(Folder, "*.gafm").Order(StringComparer.OrdinalIgnoreCase))
                {
                    string id = Path.GetFileName(file);
                    if (Catalog.Any(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                        || id.Equals(Speller.Id, StringComparison.OrdinalIgnoreCase)
                        || Retired.Contains(id, StringComparer.OrdinalIgnoreCase)
                        || id.Equals(Speller2.Id, StringComparison.OrdinalIgnoreCase)
                        || id.Equals(OldSpeller.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new(id, Path.GetFileNameWithoutExtension(file), new FileInfo(file).Length, "", "",
                        double.NaN, double.NaN, double.NaN, double.NaN));
                }
        }
        catch (Exception e) { App.Log(e); }
        return list;
    }

    public static List<ModelInfo> InstalledModels() => All().Where(Installed).ToList();

    public static ModelInfo? Find(string id) => All().FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>At start: the model chosen in the settings, or the built-in one if that file is gone or broken.</summary>
    public static (CharModel Model, long Ms) LoadAtStart(Settings settings)
    {
        _settings = settings;
        DeleteRetired();
        var watch = Stopwatch.StartNew();
        if (settings.Model.Length > 0 && Find(settings.Model) is { } m && Installed(m))
        {
            try
            {
                var model = Open(m);
                Current = m;
                return (model, watch.ElapsedMilliseconds);
            }
            catch (Exception e) { App.Log(e); Error = e.Message; }
        }
        Current = BuiltIn;
        return (LoadBuiltIn(), watch.ElapsedMilliseconds);
    }

    private static void DeleteRetired()
    {
        foreach (string id in Retired)
            try
            {
                string path = Path.Combine(Folder, id);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e) { App.Log(e); }
    }

    private static CharModel Open(ModelInfo m) => m.BuiltIn ? LoadBuiltIn() : CharModel.Load(PathOf(m), int8: true);

    private static WordList? _words;

    /// <summary>The word list built into the exe: the typo search is bolder with a word that is not in it.</summary>
    public static WordList Words => _words ??= LoadWords();

    private static WordList LoadWords()
    {
        using Stream stream = typeof(Models).Assembly.GetManifestResourceStream("greek-words.gafw")
                              ?? throw new FileNotFoundException("The word list is missing from the exe.");
        return WordList.Load(stream);
    }

    public static CharModel LoadBuiltIn()
    {
        using Stream stream = typeof(Models).Assembly.GetManifestResourceStream(BuiltInResource)
                              ?? throw new FileNotFoundException("The model is missing from the exe.");
        // 8-bit weights, as in every test: the same words as 32-bit, in little over half the time.
        return CharModel.Load(stream, int8: true);
    }

    /// <summary>A model chosen before it was on this PC: it is switched to once it has downloaded.</summary>
    private static ModelInfo? _wanted, _wantedSpeller;

    /// <summary>The keyboard and spellcheck model last chosen from the lists (a failed download of it is shown).</summary>
    public static ModelInfo? Chosen { get; private set; }
    public static ModelInfo? ChosenSpeller { get; private set; }

    /// <summary>Chooses a keyboard or spellcheck model: switches to it, downloading it first if it is not here.</summary>
    public static void Pick(ModelInfo m)
    {
        bool spell = IsSpeller(m);
        if (_replacing is { } r && IsSpeller(r.New) == spell && r.New != m) _replacing = null;   // another was picked meanwhile: keep the old one
        if (spell) ChosenSpeller = m;
        else Chosen = m;
        if (Installed(m))
        {
            if (spell) PickSpeller(m);
            else { _wanted = null; Use(m); }
            return;
        }
        if (spell) _wantedSpeller = m;
        else _wanted = m;
        Download(m);
        Ui.Refresh();
    }

    private static void PickSpeller(ModelInfo m)
    {
        _wantedSpeller = null;
        App.Change(s => { s.Spellcheck = true; s.Spelling = true; s.Spellcheck2 = m == Speller2; });
    }

    /// <summary>Spelling without a spellcheck model: the keyboard model checks words by itself.</summary>
    public static void PickNoSpeller()
    {
        ChosenSpeller = _wantedSpeller = null;
        _replacing = null;
        App.Change(s => s.Spellcheck = false);
    }

    /// <summary>Loads a model in the background, then makes it the one in use (and remembers the choice).</summary>
    public static void Use(ModelInfo m)
    {
        if (Switching != null || m == Current || !Installed(m)) return;
        Switching = m;
        Error = null;
        Ui.Refresh();
        Task.Run(() =>
        {
            var watch = Stopwatch.StartNew();
            try
            {
                var model = Open(m);
                long ms = watch.ElapsedMilliseconds;
                App.OnMain(() =>
                {
                    Switching = null;
                    Current = m;
                    App.UseModel(model, ms);
                    App.Change(s => s.Model = m.Id);
                    Replaced(m);
                });
            }
            catch (Exception e)
            {
                App.OnMain(() =>
                {
                    App.Log(e);
                    Switching = null;
                    Error = e.Message;
                    Ui.Refresh();
                });
            }
        });
    }

    /// <summary>Downloads a model of the catalog into the models folder, checking its SHA-256.</summary>
    public static void Download(ModelInfo m)
    {
        if (m.Url.Length == 0 || Downloads.ContainsKey(m.Id) || Installed(m)) return;
        Downloads[m.Id] = 0;
        Failed.Remove(m.Id);
        Error = null;
        Ui.Refresh();
        Task.Run(async () =>
        {
            string part = PathOf(m) + ".part";
            try
            {
                Directory.CreateDirectory(Folder);
                using (var response = await Updater.Http.GetAsync(m.Url, HttpCompletionOption.ResponseHeadersRead))
                {
                    response.EnsureSuccessStatusCode();
                    long total = response.Content.Headers.ContentLength ?? m.Bytes;
                    await using var from = await response.Content.ReadAsStreamAsync();
                    await using var to = File.Create(part);
                    var buffer = new byte[81920];
                    long got = 0;
                    int read, shown = -1;
                    while ((read = await from.ReadAsync(buffer)) > 0)
                    {
                        await to.WriteAsync(buffer.AsMemory(0, read));
                        got += read;
                        int percent = total > 0 ? (int)Math.Min(99, got * 100 / total) : 0;
                        if (percent != shown) { shown = percent; App.OnMain(() => { Downloads[m.Id] = percent; Ui.Refresh(); }); }
                    }
                }
                string actual;
                await using (var file = File.OpenRead(part))
                    actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(file));
                if (actual != m.Sha256) throw new InvalidDataException("The download does not match the release (SHA-256).");
                if (m == Speller || m == Speller2) SpellModel.Load(part);   // make sure it opens before it is offered
                else CharModel.Load(part);
                File.Move(part, PathOf(m), true);
                App.OnMain(() =>
                {
                    Downloads.Remove(m.Id);
                    if (m == Speller || m == Speller2) App.SpellerDownloaded(m);
                    if (m == _wantedSpeller) PickSpeller(m);
                    if (IsSpeller(m)) Replaced(m);
                    if (m == _wanted) { _wanted = null; Use(m); }
                    Ui.Refresh();
                });
            }
            catch (Exception e)
            {
                try { File.Delete(part); } catch { }
                App.OnMain(() =>
                {
                    App.Log(e);
                    Downloads.Remove(m.Id);
                    Failed.Add(m.Id);
                    if (m == _wanted) _wanted = null;
                    if (m == _wantedSpeller) _wantedSpeller = null;
                    Ui.Refresh();
                });
            }
        });
    }

    /// <summary>Deletes a downloaded or added model. The one in use and the built-in one stay.</summary>
    public static void Delete(ModelInfo m)
    {
        if (m.BuiltIn || m == Current || Switching == m) return;
        bool spell = m == Speller || m == Speller2;
        // A spellcheck model in use is let go of first. Deleting on the Epsilon 1.1 row also removes the first model.
        if (spell && (App.SpellerInfo == m || m == Speller && App.SpellerInfo == OldSpeller)) App.DropSpeller();
        try
        {
            File.Delete(PathOf(m));
            if (m == Speller) File.Delete(PathOf(OldSpeller));
        }
        catch (Exception e) { App.Log(e); Error = e.Message; }
        Failed.Remove(m.Id);
        // The other spellcheck model, if it is here, takes over.
        if (spell) App.Change(s => { if (m == Speller2) s.Spellcheck2 = false; else if (Installed(Speller2)) s.Spellcheck2 = true; });
        Ui.Refresh();
    }

    /// <summary>The models "keep only the one in use" would delete.</summary>
    public static List<ModelInfo> Others() => InstalledModels().Where(m => !m.BuiltIn && m != Current && Switching != m).ToList();

    public static void KeepOnlyCurrent()
    {
        foreach (var m in Others()) Delete(m);
    }

    /// <summary>On uninstall: the downloaded models go too.</summary>
    public static void RemoveAll()
    {
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
        catch (Exception e) { App.Log(e); }
    }
}
