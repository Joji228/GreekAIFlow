using static GreekAIFlow.App.Gdip;

namespace GreekAIFlow.App;

/// <summary>
/// The two drop-down lists of the Models page, drawn by the app like everything else: a box that shows the model in
/// use, and a list under it to choose another, download it or delete it.
/// </summary>
internal static partial class Ui
{
    private enum Menu { None, Keyboard, Spelling }

    private static Menu _menu;
    private static RectF _menuAt;     // the open list's box, in the window's coordinates
    private static RectF _menuBox;    // the list as last drawn (the page check asks that it fits the window)
    private static int _menuFirst, _menuShown, _menuCount;

    /// <summary>What a closed box shows.</summary>
    private readonly record struct Shown(string Name, string? Tag, string Line, bool Warn = false, string? Button = null,
        Action? Act = null, int? Progress = null, string? Help = null, bool Dim = false);

    /// <summary>One row of an open list.</summary>
    private readonly record struct Option(string Id, string Name, string? Tag, string Line, bool Selected, Action Choose,
        string? Chip = null, Action? ChipAct = null, Action? Delete = null, int? Progress = null, string? Help = null,
        bool Warn = false, bool Busy = false);

    // ------------------------------------------------------------------ what there is to choose

    private static string? KeyboardTag(ModelInfo m) =>
        m.BuiltIn ? Texts.TagRecommended : m.Custom ? Texts.TagOwn : m.Id == "epsilon-1.gafm" ? Texts.TagOld : null;

    private static Shown KeyboardShown()
    {
        ModelInfo m = Models.Current;
        var shown = new Shown(m.Name, KeyboardTag(m), Texts.ModelLine(m));
        if (Models.Switching is { } next) return shown with { Line = Texts.LoadingModel(next.Name) };
        foreach (ModelInfo other in Models.Catalog)
        {
            if (Models.Progress(other) is int p) return shown with { Line = Texts.DownloadingModel(other.Name, p), Progress = p };
            if (other == Models.Chosen && Models.DownloadFailed(other) && !Models.Installed(other))
                return shown with { Line = Texts.DownloadFailedFor(other.Name), Warn = true, Button = Texts.Retry, Act = () => Models.Pick(other) };
        }
        return shown;
    }

    private static List<Option> KeyboardOptions() => Models.All().Select(m =>
    {
        bool current = m == Models.Current, installed = Models.Installed(m);
        ModelInfo model = m;
        return new Option("opt:kb:" + (m.BuiltIn ? "builtin" : m.Id), m.Name, KeyboardTag(m), Texts.ModelLine(m), current,
            () => Models.Pick(model),
            Chip: installed ? null : Models.DownloadFailed(m) ? Texts.Retry : Texts.DownloadSize(m.Bytes),
            Delete: !installed || current || m.BuiltIn ? null : () =>
            {
                if (model.Custom) { _deleteTarget = model; _dialog = Dialog.ConfirmDelete; _focus = "dlg:cancel"; CloseMenu(); }
                else Models.Delete(model);
            },
            Progress: Models.Progress(m), Busy: Models.Switching == m);
    }).ToList();

    /// <summary>The spellcheck model picked: the one in use, or else the one that is to be downloaded (null: none).</summary>
    private static ModelInfo? PickedSpeller
    {
        get
        {
            if (!S.Spellcheck) return null;
            ModelInfo? m = Models.ActiveSpeller;
            if (m == Models.OldSpeller) return Models.Speller;   // the first model stands in the newer one's place
            return m ?? Models.Speller2;   // with neither here yet, Epsilon 2 is the one offered
        }
    }

    /// <summary>What a spellcheck model says instead of its usual line, while there is something to say.</summary>
    private static string SpellerStatus(ModelInfo info)
    {
        bool first = info == Models.Speller, outdated = first && Models.SpellerOutdated, progress = Models.Progress(info) != null;
        bool wanted = first ? !S.Spellcheck2 : S.Spellcheck2;   // the one picked, so the one an error is about
        if (App.SpellerError is { } error && wanted) return Texts.ModelFailed(error);
        if (App.SpellerLoading && wanted && Models.Installed(info)) return Texts.Loading;
        if (outdated) return progress ? Texts.SpellerUpdating(info.Name)
            : Models.DownloadFailed(info) ? Texts.SpellerUpdateFailed(info.Name) : Texts.SpellerUpdateReady(info.Name);
        return "";
    }

    private static bool SpellerWarns(ModelInfo info, string status) =>
        status.Length > 0 && (App.SpellerError != null || Models.DownloadFailed(info));

    private static Shown SpellerShown()
    {
        ModelInfo? m = PickedSpeller;
        var shown = new Shown(Texts.NoSpeller, null, Texts.NoSpellerLine, Dim: !S.Spelling);
        bool outdated = false, here = true;
        if (m != null)
        {
            bool first = m == Models.Speller;
            outdated = first && Models.SpellerOutdated;
            here = first ? Models.SpellerHere != null : Models.Installed(m);
            string status = SpellerStatus(m);
            shown = new Shown(outdated ? Models.OldSpeller.Name : m.Name, outdated ? Texts.TagUpdate : first ? null : Texts.TagNew,
                status.Length > 0 ? status : first ? Texts.SpellerLine : Texts.Speller2Line, SpellerWarns(m, status),
                Help: first ? Texts.InfoSpeller : Texts.InfoSpeller2, Dim: !S.Spelling);
        }
        // A download under way (of this model, or of another about to take over), or a failed one of the model wanted.
        ModelInfo? wanted = !S.Spellcheck ? null : S.Spellcheck2 ? Models.Speller2 : Models.Speller;
        foreach (ModelInfo other in new[] { Models.Speller, Models.Speller2 })
        {
            if (Models.Progress(other) is int p)
                return outdated && other == m ? shown with { Progress = p }
                    : shown with { Line = Texts.DownloadingModel(other.Name, p), Warn = false, Progress = p };
            if ((other == Models.ChosenSpeller || other == wanted) && !(outdated && other == m)
                && Models.DownloadFailed(other) && !Models.Installed(other))
                return shown with { Line = Texts.DownloadFailedFor(other.Name), Warn = true, Button = Texts.Retry, Act = () => Models.Pick(other) };
        }
        if (m != null && !here) return shown with { Button = Texts.DownloadSize(m.Bytes), Act = () => Models.Pick(m) };
        if (m != null && outdated) return shown with { Button = Texts.UpdateSize(m.Bytes), Act = () => Models.Download(Models.Speller) };
        return shown;
    }

    private static List<Option> SpellerOptions()
    {
        ModelInfo? picked = PickedSpeller;
        var list = new List<Option>();
        foreach (ModelInfo m in new[] { Models.Speller, Models.Speller2 })
        {
            bool first = m == Models.Speller, outdated = first && Models.SpellerOutdated;
            bool here = first ? Models.SpellerHere != null : Models.Installed(m);
            string status = SpellerStatus(m);
            ModelInfo model = m, use = outdated ? Models.OldSpeller : m;
            list.Add(new Option("opt:sp:" + m.Id, outdated ? Models.OldSpeller.Name : m.Name,
                outdated ? Texts.TagUpdate : first ? null : Texts.TagNew,
                status.Length > 0 ? status : first ? Texts.SpellerLine : Texts.Speller2Line,
                m == picked, () => Models.Pick(use),
                Chip: !here ? Models.DownloadFailed(m) ? Texts.Retry : Texts.DownloadSize(m.Bytes)
                    : outdated ? Texts.UpdateSize(m.Bytes) : null,
                ChipAct: outdated ? () => Models.Download(Models.Speller) : null,
                Delete: here && Models.Progress(m) == null ? () => Models.Delete(model) : null,
                Progress: Models.Progress(m), Help: first ? Texts.InfoSpeller : Texts.InfoSpeller2,
                Warn: SpellerWarns(m, status)));
        }
        list.Add(new Option("opt:sp:none", Texts.NoSpeller, null, Texts.NoSpellerLine, picked == null, Models.PickNoSpeller));
        return list;
    }

    private static List<Option> MenuOptions() => _menu == Menu.Keyboard ? KeyboardOptions() : SpellerOptions();

    // ------------------------------------------------------------------ the closed box

    private static float SelectTextWidth(Canvas c, float w, Shown s) =>
        w - 14 - 44 - (s.Button is { } b ? ButtonWidth(c, b) - 6 + 8 : 0);

    private static float SelectHeight(Canvas c, float w, Shown s) =>
        MathF.Max(56, 30 + c.Measure(s.Line, Font.Small, SelectTextWidth(c, w, s)).H + 10);

    /// <summary>A name with its ⓘ and tag after it, on one line of <paramref name="room"/> width.</summary>
    private static void NameLine(Canvas c, string helpId, float x, float y, float room, string name, string? tag, string? help, uint color)
    {
        float tagW = tag != null ? c.Measure(Caps(tag), Font.Label).W + 20 : 0, helpW = help != null ? 22 : 0;
        float nw = c.Measure(name, Font.BodyBold).W, shown = MathF.Min(nw, room - helpW - (tag != null ? tagW + 8 : 0) - 4);
        c.Line(name, new RectF(x, y, shown + 4, 20), Font.BodyBold, color);
        float ax = x + shown + 6;
        if (help != null) { Info(c, helpId, ax + 9, y + 10, help); ax += 22; }
        if (tag != null) Tag(c, tag, ax + 2, y + 1, tag == Texts.TagOld || tag == Texts.TagOwn ? Pal.Text2 : Pal.ClayHi);
    }

    private static void SelectBox(Canvas c, string id, RectF r, Shown s, Menu menu)
    {
        bool open = _menu == menu;
        float hover = HoverOf(id);
        c.Fill(r, Pal.Mix(Pal.Field, 0xFF1F1A16, hover), 10);
        c.Stroke(r, open ? Pal.Clay : Pal.Mix(Pal.Line, 0xFF5E534B, hover), 10, open ? 1.5f : 1);
        Hotspot(id, r, () => ToggleMenu(menu));
        FocusRing(c, id, r, 10);

        float tw = SelectTextWidth(c, r.W, s);
        NameLine(c, "i:" + id, r.X + 14, r.Y + 9, tw, s.Name, s.Tag, s.Help, s.Dim ? Pal.Text2 : Pal.Cream);
        c.Text(s.Line, r.X + 14, r.Y + 30, tw, Font.Small, s.Warn ? Pal.Ochre : Pal.Stone);

        // The chevron, turning over as the list opens.
        float t = Anim("chev:" + id, open ? 1 : 0), cx = r.Right - 22, cy = r.Y + r.H / 2;
        uint ink = Pal.Mix(Pal.Text2, Pal.ClayHi, MathF.Max(hover, t));
        c.Line(cx - 5, cy - 2.5f + 5 * t, cx, cy + 2.5f - 5 * t, ink, 1.8f);
        c.Line(cx, cy + 2.5f - 5 * t, cx + 5, cy - 2.5f + 5 * t, ink, 1.8f);

        if (s.Button is { } text && s.Act is { } act)
        {
            float bw = ButtonWidth(c, text) - 6;
            Button(c, id + ":act", new RectF(r.Right - 44 - bw, r.Y + r.H / 2 - 16, bw, 32), text, false, act);
        }
        if (s.Progress is int p)
        {
            var track = new RectF(r.X + 14, r.Bottom - 5, r.W - 28, 3);
            c.Fill(track, Pal.OffTrack, 1.5f);
            c.Fill(new RectF(track.X, track.Y, track.W * p / 100f, 3), Pal.Clay, 1.5f);
        }
        if (open) _menuAt = new RectF(r.X, r.Y - (_inPage ? _scroll : 0), r.W, r.H);
    }

    // ------------------------------------------------------------------ the open list

    private static void ToggleMenu(Menu menu)
    {
        if (_menu == menu) { CloseMenu(); return; }
        _menu = menu;
        _menuFirst = 0;
        Anims["menu"] = 0;
        if (_focusVisible) _focus = MenuOptions().FirstOrDefault(o => o.Selected).Id;
        Refresh();
    }

    private static void CloseMenu()
    {
        if (_menu == Menu.None) return;
        if (_focus?.StartsWith("opt:") == true || _focus?.StartsWith("menu:") == true || _focus?.StartsWith("i:opt:") == true)
            _focus = _menu == Menu.Keyboard ? "sel:kb" : "sel:sp";
        _menu = Menu.None;
        Refresh();
    }

    /// <summary>Up and Down in an open list: to the row before or after (scrolling a list too long for the window).</summary>
    private static void MenuMove(int step)
    {
        List<Option> options = MenuOptions();
        int at = options.FindIndex(o => _focus == o.Id || _focus == o.Id + ":delete");
        int to = at < 0 ? options.FindIndex(o => o.Selected) : Math.Clamp(at + step, 0, options.Count - 1);
        if (to < 0) to = 0;
        _focus = options[to].Id;
        _focusVisible = true;
        if (_menuShown > 0) _menuFirst = Math.Clamp(_menuFirst, Math.Max(0, to - _menuShown + 1), to);
        Refresh();
    }

    private static void MenuScroll(int rows)
    {
        int first = Math.Clamp(_menuFirst + rows, 0, Math.Max(0, _menuCount - _menuShown));
        if (first == _menuFirst) return;
        _menuFirst = first;
        Refresh();
    }

    private const float MenuRow = 54, MenuPad = 6, MenuFoot = 45;

    /// <summary>The open list, over the dimmed page: under its box, or above it where there is no room below.</summary>
    private static void DrawMenu(Canvas c)
    {
        List<Option> options = MenuOptions();
        float foot = _menu == Menu.Keyboard ? MenuFoot : 0;
        float x = _menuAt.X, w = _menuAt.W;
        float below = H - 8 - (_menuAt.Bottom + 6), above = _menuAt.Y - 6 - PageTop;
        float full = 2 * MenuPad + options.Count * MenuRow + foot;
        bool down = full <= below || below >= above;
        _menuCount = options.Count;
        _menuShown = Math.Clamp((int)(((down ? below : above) - 2 * MenuPad - foot) / MenuRow), 1, options.Count);
        _menuFirst = Math.Clamp(_menuFirst, 0, options.Count - _menuShown);
        float h = 2 * MenuPad + _menuShown * MenuRow + foot;
        float t = Anim("menu", 1), slide = (1 - t) * (down ? -8 : 8);
        var box = new RectF(x, (down ? _menuAt.Bottom + 6 : _menuAt.Y - 6 - h) + slide, w, h);
        _menuBox = box;

        // Only the list takes clicks and Tab now; a click anywhere else closes it.
        Hots.Clear();
        _tip = null;
        _editAt = null;
        c.Backdrop(new RectF(Side, 0, W - Side, H), (uint)(0x66 * t) << 24);
        Hotspot("menu:out", new RectF(0, 0, W, H), CloseMenu, focusable: false);
        // The box whose list this is stays lit above the dimmed page (a click on it closes the list again).
        SelectBox(c, _menu == Menu.Keyboard ? "sel:kb" : "sel:sp", _menuAt, _menu == Menu.Keyboard ? KeyboardShown() : SpellerShown(), _menu);
        // A soft shadow: three outlines of the list, a little lower, each narrower and darker. (Outlines cost only their
        // edge to draw; filled shapes as large as the list would be painted over almost entirely.)
        var shade = new RectF(box.X, box.Y + 4, box.W, box.H);
        c.Stroke(shade.Inflate(6), 0x14000000, 18, 12);
        c.Stroke(shade.Inflate(3.5f), 0x1A000000, 15.5f, 7);
        c.Stroke(shade.Inflate(1.5f), 0x22000000, 13.5f, 3);
        c.Fill(box, 0xFF2E2621, 12);
        c.Stroke(box, 0xFF54483F, 12);
        Hotspot("menu:box", box, () => { }, focusable: false);

        float y = box.Y + MenuPad;
        for (int i = _menuFirst; i < _menuFirst + _menuShown; i++, y += MenuRow) DrawOption(c, options[i], new RectF(x + MenuPad, y, w - 2 * MenuPad, MenuRow));

        // More rows than fit: a thin bar says where the list is.
        if (_menuShown < _menuCount)
        {
            float track = _menuShown * MenuRow, thumb = track * _menuShown / _menuCount;
            c.Fill(new RectF(box.Right - 5, box.Y + MenuPad + (track - thumb) * _menuFirst / (_menuCount - _menuShown), 3, thumb), 0x66B9AEA4, 1.5f);
        }
        if (foot > 0)
        {
            y += 4;
            c.Line(box.X + 16, y, box.Right - 16, y, Pal.Line);
            var keep = Models.Others().Count > 0;
            var folder = QuietButton(c, "menu:folder", box.Right - MenuPad - 6, y + 6, Texts.OpenFolder, () => App.Open(Models.Folder));
            if (keep)
                QuietButton(c, "menu:keep", folder.X - 8, y + 6, Texts.KeepOnly, () => { CloseMenu(); _dialog = Dialog.ConfirmKeepOne; _focus = "dlg:cancel"; Refresh(); });
        }
    }

    /// <summary>"Delete" in a list row: quiet text until pointed at. Drawn from its right edge; returns its left edge.</summary>
    private static float DeleteLink(Canvas c, string id, float right, float cy, Action click)
    {
        float w = c.Measure(Texts.Delete, Font.SmallBold).W + 22;
        var r = new RectF(right - w, cy - 14, w, 28);
        float hover = HoverOf(id);
        if (hover > 0) c.Fill(r, Pal.Mix(0x00181411, Pal.Field, hover), 14);
        c.Centered(Texts.Delete, r, Font.SmallBold, Pal.Mix(Pal.Stone, Pal.ClayHi, hover));
        Hotspot(id, r, click);
        FocusRing(c, id, r.Inflate(-1), 13);
        return r.X;
    }

    private static void DrawOption(Canvas c, Option o, RectF row)
    {
        float hover = HoverOf(o.Id);
        if (o.Selected) c.Fill(row.Inflate(-1), 0x1CE2703A, 9);
        if (hover > 0) c.Fill(row.Inflate(-1), Pal.Mix(0x00413730, 0x66554840, hover), 9);
        Hotspot(o.Id, row, () => { CloseMenu(); o.Choose(); });
        FocusRing(c, o.Id, row.Inflate(-3), 8);

        float cx = row.X + 18, cy = row.Y + row.H / 2;
        c.Ring(cx, cy, 7, o.Selected ? Pal.Clay : Pal.Mix(Pal.Stone, Pal.Text2, hover), 1.5f);
        if (o.Selected) c.Circle(cx, cy, 3.6f, Pal.Clay);

        // From the right: what the row can do, then its name and line in the room that is left.
        float right = row.Right - 10;
        if (o.Progress is int p)
        {
            var track = new RectF(right - 132, cy - 2, 92, 4);
            c.Fill(track, Pal.OffTrack, 2);
            c.Fill(new RectF(track.X, track.Y, track.W * p / 100f, 4), Pal.Clay, 2);
            c.Text($"{p}%", right - 34, cy - 9, 34, Font.SmallBold, Pal.Cream, Align.Far);
            right = track.X - 10;
        }
        else if (o.Busy)
        {
            float lw = c.Measure(Texts.Loading, Font.SmallBold).W + 2;
            c.Line(Texts.Loading, new RectF(right - lw, row.Y, lw + 2, row.H), Font.SmallBold, Pal.Text2);
            right -= lw + 10;
        }
        else if (o.Chip is { } chip)
        {
            float bw = ButtonWidth(c, chip) - 6;
            Button(c, o.Id + ":get", new RectF(right - bw, cy - 16, bw, 32), chip, false,
                o.ChipAct ?? (() => { CloseMenu(); o.Choose(); }));
            right -= bw + 10;
        }
        else if (o.Selected)
        {
            float iw = c.Measure(Texts.InUse, Font.SmallBold).W + 2;
            c.Line(Texts.InUse, new RectF(right - iw, row.Y, iw + 2, row.H), Font.SmallBold, Pal.ClayHi);
            right -= iw + 12;
        }
        if (o.Delete is { } delete)
            right = DeleteLink(c, o.Id + ":delete", right, cy, delete) - 8;

        float left = row.X + 36, room = MathF.Max(60, right - left);
        NameLine(c, "i:" + o.Id, left, row.Y + 8, room, o.Name, o.Tag, o.Help, o.Selected ? Pal.ClayHi : Pal.Cream);
        c.Line(o.Line, new RectF(left, row.Y + 29, room, 18), Font.Small, o.Warn ? Pal.Ochre : Pal.Stone);
    }
}
