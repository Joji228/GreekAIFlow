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
    /// <summary>Test models for developer mode: kept on their own branch, out of the releases.</summary>
    private const string DevModels = "https://raw.githubusercontent.com/Joji228/GreekAIFlow/dev-models/";

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GreekAIFlow", "models");

    // Test results: the same 500 sentences per test for every model, in the app's own engine; speed is the engine's
    // time per word on one core of a 2.1 GHz server CPU (a laptop core is usually about as fast or faster).
    public static readonly ModelInfo BuiltIn = new("", "Epsilon 1.1", 13_363_528, "", "",
        80.8, 75.6, 98.2, 7.2);

    public static readonly ModelInfo[] Catalog =
    [
        BuiltIn,
        new("epsilon-1.1-large.gafm", "Epsilon 1.1 Large", 19_667_466, Release + "epsilon-1.1-large.gafm",
            "c69ff392c59e5e82cd3feeaa9eca8f8ac4aa1aca5ba465bcb8c773324d2f0459", 78.8, 78.8, 98.6, 12.1),
        new("epsilon-1.1-small.gafm", "Epsilon 1.1 Small", 7_663_944, Release + "epsilon-1.1-small.gafm",
            "a581060cfd3b31b58a8adbca034229f2c197ae55f493db96566c0d74acbd5298", 77.0, 75.2, 97.2, 4.2),
        new("epsilon-1.gafm", "Epsilon 1", 7_663_944, Release + "gru384.gafm",
            "8ab5f1733e94d41c7a15c81f57368927dfbb459d5ee7cb3a96983525e6f35538", 73.6, 63.2, 98.4, 4.2),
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
    /// CC1, a test of the next design (developer mode only): one model that does the keyboard, accents, spelling and
    /// typos alone. While it is in use the spellcheck model is not used and spelling is on.
    /// </summary>
    public static readonly ModelInfo Cc1 = new("cc1.gafm", "CC1", 28_903_052, DevModels + "cc1.gafm",
        "9b61904ef9fdc3fd775e6e5a5efcd8b7dbdde4aabc8066194b147fdcd78cbb71", double.NaN, double.NaN, double.NaN, double.NaN);

    /// <summary>
    /// CC2 Spellcheck, a test of the next spellcheck (developer mode only): it also fixes typos (missing, extra and
    /// wrong letters). Used in place of the spellcheck model while it is switched on in developer mode.
    /// </summary>
    public static readonly ModelInfo Cc2Speller = new("cc2-spellcheck.gafm", "CC2 Spellcheck", 15_998_614, DevModels + "cc2-spellcheck.gafm",
        "51eed6ba471649d9d2cf830f63ae383b52bdb330cc30509b7ef700ee8bb836e9", double.NaN, double.NaN, double.NaN, double.NaN);
    /// <summary>How sure CC2 Spellcheck must be to change letters, and to only add an accent (as tested, 26 Dec).</summary>
    public const double Cc2Sure = 0.85, Cc2AccentSure = 0.5;

    /// <summary>The Developer tab is unlocked and its features are switched on.</summary>
    public static bool DevOn => _settings is { Developer: true, DevFeatures: true };
    /// <summary>CC2 Spellcheck is chosen and here (developer features).</summary>
    public static bool Cc2SpellOn => DevOn && _settings!.Cc2Spell && Installed(Cc2Speller);
    /// <summary>The spellcheck model to use: CC2 Spellcheck when chosen, else the one on the Spelling page.</summary>
    public static ModelInfo? ActiveSpeller => Cc2SpellOn ? Cc2Speller : SpellerHere;

    /// <summary>The spellcheck model on this PC: the current one, else the first one, else none.</summary>
    public static ModelInfo? SpellerHere => Installed(Speller) ? Speller : File.Exists(PathOf(OldSpeller)) ? OldSpeller : null;
    /// <summary>Only the first spellcheck model is here: an improved one can be downloaded.</summary>
    public static bool SpellerOutdated => SpellerHere == OldSpeller;

    /// <summary>The app's settings (the same object the app changes), for developer mode.</summary>
    private static Settings? _settings;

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

    /// <summary>The catalog (and CC1 in developer mode), then the user's own .gafm files in the models folder.</summary>
    public static List<ModelInfo> All()
    {
        var list = Catalog.ToList();
        if (DevOn) list.Add(Cc1);
        try
        {
            if (Directory.Exists(Folder))
                foreach (string file in Directory.GetFiles(Folder, "*.gafm").Order(StringComparer.OrdinalIgnoreCase))
                {
                    string id = Path.GetFileName(file);
                    if (Catalog.Any(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                        || id.Equals(Speller.Id, StringComparison.OrdinalIgnoreCase)
                        || id.Equals(Cc1.Id, StringComparison.OrdinalIgnoreCase)
                        || id.Equals(Cc2Speller.Id, StringComparison.OrdinalIgnoreCase)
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
    public static (CharModel Model, FixHead? Fixer, long Ms) LoadAtStart(Settings settings)
    {
        _settings = settings;
        var watch = Stopwatch.StartNew();
        if (settings.Model.Length > 0 && Find(settings.Model) is { } m && Installed(m))
        {
            try
            {
                var (model, fixer) = Open(m);
                Current = m;
                return (model, fixer, watch.ElapsedMilliseconds);
            }
            catch (Exception e) { App.Log(e); Error = e.Message; }
        }
        Current = BuiltIn;
        return (LoadBuiltIn(), null, watch.ElapsedMilliseconds);
    }

    /// <summary>A model file: a keyboard model, or a CC1 file (its trunk is the keyboard model, its head the speller).</summary>
    private static (CharModel Model, FixHead? Fixer) Open(ModelInfo m)
    {
        if (m.BuiltIn) return (LoadBuiltIn(), null);
        string path = PathOf(m);
        if (FixHead.IsCc1(path))
        {
            var fixer = FixHead.Load(path, int8: true);   // 8-bit: about twice as fast, the same fixes in the tests
            return (fixer.Trunk, fixer);
        }
        return (CharModel.Load(path, int8: true), null);
    }

    public static CharModel LoadBuiltIn()
    {
        using Stream stream = typeof(Models).Assembly.GetManifestResourceStream(BuiltInResource)
                              ?? throw new FileNotFoundException("The model is missing from the exe.");
        // 8-bit weights, as in every test: the same words as 32-bit, in little over half the time.
        return CharModel.Load(stream, int8: true);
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
                var (model, fixer) = Open(m);
                long ms = watch.ElapsedMilliseconds;
                App.OnMain(() =>
                {
                    Switching = null;
                    Current = m;
                    App.UseModel(model, fixer, ms);
                    App.Change(s => s.Model = m.Id);
                    if (m == Cc1 && !DevOn) Use(BuiltIn);   // developer features were switched off while it loaded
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
                if (m == Speller || m == Cc2Speller) SpellModel.Load(part);   // make sure it opens before it is offered
                else if (m == Cc1) FixHead.Load(part);
                else CharModel.Load(part);
                File.Move(part, PathOf(m), true);
                App.OnMain(() =>
                {
                    Downloads.Remove(m.Id);
                    if (m == Speller) App.SpellerDownloaded();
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
                    Ui.Refresh();
                });
            }
        });
    }

    /// <summary>Deletes a downloaded or added model. The one in use and the built-in one stay.</summary>
    public static void Delete(ModelInfo m)
    {
        if (m.BuiltIn || m == Current || Switching == m) return;
        if (m == Speller || (m == Cc2Speller && App.SpellerInfo == Cc2Speller)) App.DropSpeller();
        try
        {
            File.Delete(PathOf(m));
            if (m == Speller) File.Delete(PathOf(OldSpeller));   // Delete on the Spelling page removes either
        }
        catch (Exception e) { App.Log(e); Error = e.Message; }
        Failed.Remove(m.Id);
        if (m == Cc2Speller) App.Change(s => s.Cc2Spell = false);   // back to the spellcheck model, if it is here
        Ui.Refresh();
    }

    /// <summary>The models "keep only the one in use" would delete.</summary>
    public static List<ModelInfo> Others() => InstalledModels().Where(m => !m.BuiltIn && m != Cc1 && m != Current && Switching != m).ToList();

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
