using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace GreekAIFlow.App;

/// <summary>
/// Finds and installs new versions from the project's GitHub releases.
///
/// A check reads the latest release (tag, file, and the file's SHA-256 that GitHub records). An install downloads
/// the file and checks its hash. For the installed copy (Setup.cs) that file is the new setup, which replaces it
/// and starts it again. A portable copy takes the zip: it puts the new versioned exe next to the running one, starts
/// it with --updated-from and quits; the new copy waits for the old one to exit, deletes the old exe and moves "start
/// with Windows" to itself. Settings and exceptions carry over. Only the release info is fetched: nothing about the
/// user is sent.
///
/// Checks run when the app starts, when the PC wakes from sleep, and every day at 10:00 (see App).
/// </summary>
internal static class Updater
{
    public enum State { Idle, Checking, UpToDate, Available, Downloading, Restarting, Failed }

    public static State Now { get; private set; }
    /// <summary>The newer version found, such as "0.6.0".</summary>
    public static string Latest { get; private set; } = "";
    public static int Percent { get; private set; }
    /// <summary>The download under way is the setup, for installing (not an update).</summary>
    public static bool FetchingSetup { get; private set; }

    public const string AssetName = "GreekAIFlow-win-x64.zip";
    public const string SetupName = "GreekAIFlow-Setup.exe";
    /// <summary>The release file this copy updates from.</summary>
    private static string Wanted => Setup.IsThis ? SetupName : AssetName;
    private const string ReleasesApi = "https://api.github.com/repos/Joji228/GreekAIFlow/releases/latest";
    private const string DownloadPrefix = "https://github.com/Joji228/GreekAIFlow/releases/download/";

    /// <summary>Another feed, for testing an update end to end (--update-feed URL); then any download URL is accepted.</summary>
    public static string? FeedOverride;

    private static string _zipUrl = "", _sha256 = "";
    private static int _answers;
    /// <summary>Also used for model downloads.</summary>
    public static readonly HttpClient Http = MakeClient();

    private static HttpClient MakeClient()
    {
        // A dead connection fails in 20 seconds instead of waiting out the whole download time.
        var http = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(20) }) { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GreekAIFlow/" + App.Version);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    /// <summary>The latest release: its version, and where its file of this name is, with the file's SHA-256. The URL is
    /// empty if the release has no such file from the project's own downloads.</summary>
    private static async Task<(string Tag, string Url, string Sha)> Release(string name)
    {
        string json = await Http.GetStringAsync(FeedOverride ?? ReleasesApi);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string tag = (root.GetProperty("tag_name").GetString() ?? "").TrimStart('v', 'V');
        string url = "", sha = "";
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != name) continue;
            url = asset.GetProperty("browser_download_url").GetString() ?? "";
            if (asset.TryGetProperty("digest", out var digest) && digest.GetString() is string d && d.StartsWith("sha256:"))
                sha = d["sha256:".Length..].ToLowerInvariant();
        }
        if (FeedOverride == null && !url.StartsWith(DownloadPrefix, StringComparison.Ordinal)) url = "";
        return (tag, url, sha);
    }

    private static string WorkFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GreekAIFlow", "update");

    /// <summary>Downloads a release file into the emptied work folder, showing the progress, and checks its hash.</summary>
    private static async Task<string> Download(string url, string sha, string name)
    {
        if (Directory.Exists(WorkFolder)) Directory.Delete(WorkFolder, true);
        Directory.CreateDirectory(WorkFolder);
        string path = Path.Combine(WorkFolder, name);

        using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? 0;
            await using var from = await response.Content.ReadAsStreamAsync();
            await using var to = File.Create(path);
            var buffer = new byte[81920];
            long got = 0;
            int read, shown = -1;
            while ((read = await from.ReadAsync(buffer)) > 0)
            {
                await to.WriteAsync(buffer.AsMemory(0, read));
                got += read;
                int percent = total > 0 ? (int)(got * 100 / total) : 0;
                if (percent != shown) { shown = percent; App.OnMain(() => { Percent = percent; Ui.Refresh(); }); }
            }
        }

        if (sha.Length > 0)
        {
            await using var file = File.OpenRead(path);
            string actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(file));
            if (actual != sha) throw new InvalidDataException("The download does not match the release (SHA-256).");
        }
        return path;
    }

    /// <summary>For uninstalling: the downloaded updates, and the app's folder for them if nothing else is in it.</summary>
    public static void RemoveDownloads()
    {
        if (Settings.TestHome != null) return;
        if (Directory.Exists(WorkFolder)) Directory.Delete(WorkFolder, true);
        string? local = Path.GetDirectoryName(WorkFolder);
        if (Directory.Exists(local) && !Directory.EnumerateFileSystemEntries(local).Any()) Directory.Delete(local);
    }

    /// <summary>Whether Install found no setup in the latest release (a release from before there was one).</summary>
    public static bool SetupMissing { get; private set; }
    private static System.Diagnostics.Process? _setup;

    /// <summary>For a portable copy: downloads the latest release's setup and opens it. The setup asks where to put the
    /// app, closes this copy itself, and can be cancelled.</summary>
    public static void InstallOnThisPc()
    {
        if (Now is State.Checking or State.Downloading or State.Restarting) return;
        if (_setup is { HasExited: false }) return;   // it is open already, and its file cannot be replaced
        State before = Now;
        (Now, Percent, FetchingSetup, SetupMissing) = (State.Downloading, 0, true, false);
        Ui.Refresh();
        Task.Run(async () =>
        {
            try
            {
                var (_, url, sha) = await Release(SetupName);
                if (url.Length == 0)
                {
                    App.OnMain(() => { (Now, FetchingSetup, SetupMissing) = (before, false, true); Ui.Refresh(); });
                    return;
                }
                string setup = await Download(url, sha, SetupName);
                App.OnMain(() =>
                {
                    (Now, FetchingSetup) = (before, false);
                    Ui.Refresh();
                    try { _setup = System.Diagnostics.Process.Start(setup); }
                    catch (Exception e) { App.Log(e); Now = State.Failed; Ui.Refresh(); }
                });
            }
            catch (Exception e)
            {
                App.OnMain(() => { App.Log(e); (Now, FetchingSetup) = (State.Failed, false); Ui.Refresh(); });
            }
        });
    }

    /// <summary>Looks for a newer release. A manual check reports "up to date" or a failure; an automatic one stays quiet
    /// unless it finds something, and then shows a notification by the clock.</summary>
    public static void Check(bool manual)
    {
        if (Now is State.Checking or State.Downloading or State.Restarting) return;
        if (manual) { (Now, SetupMissing) = (State.Checking, false); Ui.Refresh(); }
        Task.Run(async () =>
        {
            try
            {
                var (tag, url, sha) = await Release(Wanted);
                bool newer = Version.TryParse(tag, out var found) && found > Version.Parse(App.Version) && url.Length > 0;
                App.OnMain(() =>
                {
                    if (newer)
                    {
                        bool fresh = Now != State.Available || Latest != tag;
                        (Latest, _zipUrl, _sha256, Now) = (tag, url, sha, State.Available);
                        if (fresh && !manual) App.Notify(Texts.UpdateReadyTitle(tag), Texts.UpdateReadyBody);
                    }
                    else Now = manual ? State.UpToDate : Now == State.Available ? State.Available : State.Idle;
                    Ui.Refresh();
                    if (Now == State.UpToDate) OfferCheckAgain(++_answers);
                });
            }
            catch (Exception e)
            {
                App.OnMain(() =>
                {
                    App.Log(e);
                    if (manual) Now = State.Failed;
                    Ui.Refresh();
                });
            }
        });
    }

    /// <summary>"Up to date" stays on the button for a few seconds; then it offers a check again.</summary>
    private static async void OfferCheckAgain(int answer)
    {
        await Task.Delay(5000);
        App.OnMain(() =>
        {
            if (answer != _answers || Now != State.UpToDate) return;   // checked again meanwhile
            Now = State.Idle;
            Ui.Refresh();
        });
    }

    /// <summary>Downloads the found version, checks it, and puts it in place of this one.</summary>
    public static void Install()
    {
        if (Now != State.Available) return;
        Now = State.Downloading;
        Percent = 0;
        Ui.Refresh();
        string url = _zipUrl, sha = _sha256;
        Task.Run(async () =>
        {
            try
            {
                string work = WorkFolder;
                string zip = await Download(url, sha, Wanted);

                if (Setup.IsThis)
                {
                    App.OnMain(() =>
                    {
                        Now = State.Restarting;
                        Ui.Refresh();
                        try { App.RunSetup(zip); }
                        catch (Exception e) { App.Log(e); Now = State.Failed; Ui.Refresh(); }
                    });
                    return;
                }

                string unpacked = Path.Combine(work, "files");
                ZipFile.ExtractToDirectory(zip, unpacked);
                string exe = Directory.GetFiles(unpacked, "GreekAIFlow*.exe", SearchOption.AllDirectories).FirstOrDefault()
                             ?? throw new FileNotFoundException("No GreekAIFlow exe in the release zip.");

                string here = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
                string target = Place(exe, here)
                                ?? Place(exe, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GreekAIFlow", "app"))
                                ?? throw new IOException("Could not write the new version next to the old one.");
                string readme = Path.Combine(Path.GetDirectoryName(exe)!, "README.txt");
                try { if (File.Exists(readme)) File.Copy(readme, Path.Combine(Path.GetDirectoryName(target)!, "README.txt"), true); }
                catch (Exception e) { App.Log(e); }

                App.OnMain(() => { Now = State.Restarting; Ui.Refresh(); App.RestartInto(target); });
            }
            catch (Exception e)
            {
                App.OnMain(() => { App.Log(e); Now = State.Failed; Ui.Refresh(); });
            }
        });
    }

    /// <summary>Copies the new exe into a folder; null if that folder cannot be written.</summary>
    private static string? Place(string exe, string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, Path.GetFileName(exe));
            if (string.Equals(target, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return null;
            File.Copy(exe, target, true);
            return target;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            App.Log(e);
            return null;
        }
    }

    /// <summary>In the new copy, once the old one has exited: removes the old exe (only a GreekAIFlow exe, never this one).</summary>
    public static void RemoveOld(string oldPath)
    {
        if (string.Equals(oldPath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return;
        string name = Path.GetFileName(oldPath);
        if (!name.StartsWith("GreekAIFlow", StringComparison.OrdinalIgnoreCase) || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;
        for (int i = 0; i < 20 && File.Exists(oldPath); i++)
        {
            try { File.Delete(oldPath); }
            catch (Exception) { Thread.Sleep(250); }
        }
    }
}
