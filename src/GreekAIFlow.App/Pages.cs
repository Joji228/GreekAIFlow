using static GreekAIFlow.App.Gdip;

namespace GreekAIFlow.App;

/// <summary>What the window shows: the side bar, each page and the welcome steps.</summary>
internal static partial class Ui
{
    private const float X0 = Side + 36, CW = W - X0 - 36;
    private static readonly string[] Numerals = ["αʹ", "βʹ", "γʹ", "δʹ", "εʹ", "στʹ", "ζʹ"];

    private static Settings S => App.Settings;

    private static void DrawSidebar(Canvas c)
    {
        c.Fill(new RectF(0, 0, Side, H), Pal.Side);
        c.Line(Side - 0.5f, 0, Side - 0.5f, H, 0xFF2A231F);
        Mark(c, 22, 24, 38, S.On ? IconArt.On : IconArt.Paused, S.On ? 0 : 1);
        c.Text(Texts.Name, 70, 26, 140, Font.H2, Pal.Cream);
        if (Updater.Now == Updater.State.Available)
        {
            // A new version: the version line turns into a link to About, where the update button is.
            var line = new RectF(66, 44, 146, 22);
            float hover = HoverOf("side:update");
            c.Line($"v{App.Version} · {Texts.UpdateBadge}", new RectF(70, 46, 140, 20), Font.Small, Pal.Mix(Pal.ClayHi, 0xFFF6A47A, hover));
            Hotspot("side:update", line, () => Go(Page.About), focusable: false);
        }
        else c.Text("v" + App.Version, 70, 47, 140, Font.Small, Pal.Stone);

        string[] names = Texts.Pages;
        float y = 104;
        for (int i = 0; i < PageCount; i++)
        {
            var page = (Page)i;
            string id = $"nav:{i}";
            var r = new RectF(12, y, Side - 24, 40);
            bool on = _page == page;
            float sel = Anim("navsel:" + i, on ? 1 : 0), hover = HoverOf(id);
            if (sel > 0 || hover > 0) c.Fill(r, Pal.Mix(0x002A231F, 0xFF2A231F, Math.Max(sel, hover * 0.7f)), 9);
            if (sel > 0) c.Fill(new RectF(12, y + 11, 3, 18 * sel), Pal.Clay, 1.5f);
            c.Line(Numerals[i], new RectF(28, y, 32, 40), Font.Numeral, on ? Pal.Clay : Pal.Mix(Pal.Stone, Pal.Text2, hover));
            c.Line(names[i], new RectF(62, y, Side - 80, 40), on ? Font.BodyBold : Font.Body, on ? Pal.Cream : Pal.Mix(Pal.Text2, Pal.Cream, hover));
            Hotspot(id, r, () => Go(page));
            FocusRing(c, id, r, 9);
            y += 44;
        }

        LanguageSwitch(c, 12, H - 64 - 44, Side - 24);

        // On / paused, at the bottom: a click toggles it
        var status = new RectF(12, H - 64, Side - 24, 48);
        float hs = HoverOf("status");
        c.Fill(status, Pal.Mix(0xFF221C19, 0xFF2A231F, hs), 10);
        c.Circle(32, H - 40, 5, S.On ? Pal.Clay : Pal.Stone);
        if (S.On) c.Ring(32, H - 40, 8.5f, 0x55E2703A, 1.5f);
        c.Line(S.On ? Texts.StatusOn : Texts.StatusPaused, new RectF(48, H - 61, Side - 72, 22), Font.BodyBold, Pal.Cream);
        c.Line(S.Hotkey && App.HotkeyWorks ? Texts.StatusHint : Texts.StatusHintNoKey, new RectF(48, H - 41, Side - 72, 20), Font.Small, Pal.Stone);
        Hotspot("status", status, App.Toggle);
        FocusRing(c, "status", status, 10);
    }

    private static float Header(Canvas c, string title, string sub)
    {
        float y = 40;
        y += c.Text(title, X0, y, CW, Font.Title, Pal.Cream) + 4;
        y += c.Text(sub, X0, y, CW, Font.Body, Pal.Text2);
        return y + 18;
    }

    private static int PageCount => S.Developer ? (int)Page.Developer + 1 : (int)Page.Developer;

    private static void DrawPage(Canvas c)
    {
        if (_page == Page.Developer && !S.Developer) _page = Page.Home;
        switch (_page)
        {
            case Page.Home: DrawHome(c); break;
            case Page.Typing: DrawTyping(c); break;
            case Page.Exceptions: DrawExceptions(c); break;
            case Page.Models: DrawModels(c); break;
            case Page.VoiceType: DrawVoiceType(c); break;
            case Page.About: DrawAbout(c); break;
            case Page.Developer: DrawDeveloper(c); break;
        }
    }

    // ------------------------------------------------------------------ αʹ home

    private static void DrawHome(Canvas c)
    {
        float y = Header(c, S.On ? Texts.HomeOn : Texts.HomePaused, Texts.HomeSub);

        // the main switch
        var card = new RectF(X0, y, CW, 80);
        float hover = HoverOf("home:on");
        c.Fill(card, Pal.Mix(Pal.Card, Pal.CardHover, hover), 12);
        c.Stroke(card, S.On ? 0x66E2703A : Pal.Line, 12);
        Mark(c, X0 + 18, y + 18, 44, S.On ? IconArt.On : IconArt.Paused, S.On ? 0 : 1);
        c.Text(S.On ? Texts.MainOn : Texts.MainPaused, X0 + 78, y + 19, CW - 170, Font.H2, Pal.Cream);
        string detail = App.OffHereApp is { Length: > 0 } app && S.On ? Texts.KeptOffIn(app) : S.Hotkey && App.HotkeyWorks ? Texts.MainHint : Texts.MainHintNoKey;
        c.Text(detail, X0 + 78, y + 44, CW - 170, Font.Small, Pal.Stone);
        Toggle(c, "home:on", X0 + CW - 64, y + 28, S.On, hover);
        Hotspot("home:on", card, App.Toggle);
        FocusRing(c, "home:on", card, 12);
        y += 80 + 16;

        // three numbers
        float tw = (CW - 24) / 3;
        string speed = double.IsNaN(App.KeyMs) ? "—" : App.KeyMs < 10 ? $"{App.KeyMs:0.0} ms" : $"{App.KeyMs:0} ms";
        (string Label, string Value, string Sub)[] tiles =
        [
            (Texts.TileFixed, App.FixesTotal.ToString("#,0", Texts.Culture), Texts.TileFixedSub(App.FixesSession)),
            (Texts.TileSpeed, speed, Texts.TileSpeedSub),
            (Texts.TileModel, Models.Current.Name, App.Speller != null ? Texts.TileModelSubSpeller : Texts.TileModelSub(App.Parameters)),
        ];
        // One height for the three: the tallest description decides it (long translations wrap to two lines).
        float subH = tiles.Max(t => c.Measure(t.Sub, Font.Small, tw - 32).H);
        float tileH = Math.Max(100, 72 + subH + 14);
        for (int i = 0; i < 3; i++)
        {
            var r = new RectF(X0 + i * (tw + 12), y, tw, tileH);
            Card(c, r);
            c.Text(Caps(tiles[i].Label), r.X + 16, r.Y + 14, tw - 32, Font.Label, Pal.Stone);
            // The value stays on one line: a long one ("Epsilon 1.1 Keyboard") is drawn smaller.
            Font vf = c.Measure(tiles[i].Value, Font.Number).W <= tw - 32 ? Font.Number
                : c.Measure(tiles[i].Value, Font.H2).W <= tw - 32 ? Font.H2 : Font.BodyBold;
            var vr = new RectF(r.X + 16, r.Y + 32, tw - 32, 38);
            if (vf == Font.Number) c.Text(tiles[i].Value, vr.X, vr.Y, vr.W + 40, vf, i == 0 ? Pal.Clay : Pal.Cream);
            else c.Line(tiles[i].Value, vr, vf, i == 0 ? Pal.Clay : Pal.Cream);
            c.Text(tiles[i].Sub, r.X + 16, r.Y + 72, tw - 32, Font.Small, Pal.Stone);
        }
        y += tileH + 16;

        // try it
        float hintH = c.Measure(Texts.TryHint, Font.Small, CW - 36).H;
        var tryCard = new RectF(X0, y, CW, 16 + 20 + 4 + hintH + 12 + 42 + 16);
        Card(c, tryCard);
        c.Text(Texts.TryTitle, X0 + 18, y + 16, CW - 36, Font.BodyBold, Pal.Cream);
        c.Text(Texts.TryHint, X0 + 18, y + 40, CW - 36, Font.Small, Pal.Text2);
        TryBox(c, new RectF(X0 + 16, tryCard.Bottom - 58, CW - 32, 42));
        y = tryCard.Bottom + 16;

        c.Text(Texts.TrayTips, X0, y, CW, Font.Small, Pal.Stone);
    }

    // ------------------------------------------------------------------ βʹ typing

    private static void DrawTyping(Canvas c)
    {
        float y = Header(c, Texts.TypingTitle, Texts.TypingSub);
        (string Id, string Title, string Desc, bool On, Action Flip)[] rows =
        [
            ("t:switch", Texts.SwitchKeyboard, Texts.SwitchKeyboardDesc, S.SwitchKeyboard, () => App.Change(s => s.SwitchKeyboard = !s.SwitchKeyboard)),
            ("t:shift", Texts.DoubleShift, Texts.DoubleShiftDesc, S.SwapOnDoubleShift, () => App.Change(s => s.SwapOnDoubleShift = !s.SwapOnDoubleShift)),
            ("t:remember", Texts.RememberUndone, Texts.RememberUndoneDesc, S.RememberUndone, () => App.Change(s => s.RememberUndone = !s.RememberUndone)),
            ("t:hotkey", Texts.Hotkey, HotkeyDesc(), S.Hotkey, () => { Ui.StopRecording(); App.Change(s => s.Hotkey = !s.Hotkey); }),
            ("t:startup", Texts.Startup, Texts.StartupDesc, App.StartsWithWindows, App.FlipStartup),
        ];
        float keysW = KeysWidth(c);
        float top = y;
        y = Rows(c, y, rows, keysW + 14) + 16;
        KeysChip(c, rows, top, keysW);

        y = Label(c, Texts.Sureness, X0, y);
        Segmented(c, "sure", X0, y, CW, Texts.SurenessOptions, S.Sureness, k => App.Change(s => s.Sureness = k));
        y += 38 + 8;
        c.Text(Texts.SurenessDesc[S.Sureness], X0 + 2, y, CW, Font.Small, Pal.Text2);
    }

    /// <summary>A card of switches; <paramref name="keysRoom"/> keeps space beside the shortcut row for its keys.</summary>
    private static float Rows(Canvas c, float y, (string Id, string Title, string Desc, bool On, Action Flip)[] rows, float keysRoom = 0)
    {
        float Reserve(string id) => id == "t:hotkey" ? keysRoom : 0;
        float total = rows.Sum(r => RowHeight(c, CW, r.Title, r.Desc, Reserve(r.Id)));
        Card(c, new RectF(X0, y, CW, total));
        for (int i = 0; i < rows.Length; i++)
        {
            bool warn = rows[i].Id == "t:hotkey" && (Ui.HotkeyError != null || S.Hotkey && !App.HotkeyWorks && !Ui.Recording);
            y += ToggleRow(c, rows[i].Id, X0, y, CW, rows[i].Title, rows[i].Desc, rows[i].On, rows[i].Flip, i == 0,
                reserve: Reserve(rows[i].Id), descColor: warn ? Pal.Ochre : Ui.Recording && rows[i].Id == "t:hotkey" ? Pal.ClayHi : Pal.Stone);
        }
        return y;
    }

    // ------------------------------------------------------------------ the pause shortcut

    private static string HotkeyDesc() =>
        Ui.HotkeyError ?? (Ui.Recording ? Texts.HotkeyRecording
        : S.Hotkey && !App.HotkeyWorks ? Texts.HotkeyTaken(App.HotkeyName)
        : S.Hotkey ? Texts.HotkeyDesc : Texts.HotkeyOffDesc);

    private static string KeysText => Ui.Recording ? Texts.HotkeyPress : App.HotkeyName;

    private static float KeysWidth(Canvas c) =>
        Math.Max(c.Measure(Texts.HotkeyPress, Font.SmallBold).W, c.Measure(App.HotkeyName, Font.SmallBold).W) + 28;

    /// <summary>The shortcut's keys, left of the switch: a click, or Enter, waits for new ones.</summary>
    private static void KeysChip(Canvas c, (string Id, string Title, string Desc, bool On, Action Flip)[] rows, float y, float w)
    {
        foreach (var r in rows)
        {
            float h = RowHeight(c, CW, r.Title, r.Desc, r.Id == "t:hotkey" ? w + 14 : 0);
            if (r.Id != "t:hotkey") { y += h; continue; }
            var chip = new RectF(X0 + CW - 60 - 14 - w, y + h / 2 - 15, w, 30);
            Keycap(c, Ui.KeysId, chip, KeysText, Ui.Recording, S.Hotkey, () => { if (Ui.Recording) Ui.StopRecording(); else Ui.StartRecording(); });
            return;
        }
    }

    /// <summary>A key, or keys, drawn as a keycap: a click waits for new ones (<paramref name="rec"/>).</summary>
    private static void Keycap(Canvas c, string id, RectF chip, string text, bool rec, bool lit, Action click)
    {
        float hover = HoverOf(id);
        c.Fill(chip, rec ? Pal.Field : Pal.Mix(Pal.Field, Pal.Bg, hover), 8);
        c.Stroke(chip, rec ? Pal.Clay : Pal.Mix(Pal.Line, Pal.Stone, hover), 8);
        c.Fill(new RectF(chip.X + 1, chip.Bottom - 4, chip.W - 2, 3), rec ? Pal.ClayLow : Pal.Line, 2);   // the keycap's edge
        c.Centered(text, new RectF(chip.X, chip.Y, chip.W, chip.H - 2), Font.SmallBold, rec ? Pal.ClayHi : lit ? Pal.Cream : Pal.Stone);
        Hotspot(id, chip, click);
        FocusRing(c, id, chip.Inflate(2), 9);
    }

    // ------------------------------------------------------------------ δʹ exceptions

    private static void DrawExceptions(Canvas c)
    {
        float y = Header(c, Texts.ExTitle, Texts.ExSub);
        const float pad = 22;
        float inner = CW - 2 * pad, left = X0 + pad;

        // Apps where it stays off: chips that remove on click, and a picker of the apps open now.
        var apps = S.OffIn.ToList();
        float descH = c.Measure(Texts.AppsDesc, Font.Small, inner).H;
        float chipsY = y + 62 + descH + 16;
        float chipsH = apps.Count == 0 ? 0 : ChipsHeight(c, apps.Select(App.Display), inner, 2) + 16;
        var card = new RectF(X0, y, CW, chipsY - y + chipsH + (apps.Count == 0 ? 6 : 6));
        Card(c, card);
        var addApp = QuietButton(c, "ex:addapp", X0 + CW - pad, y + 18, Texts.AddApp, () =>
        {
            if (!_appPicker) _pickerApps = PickerApps();
            _appPicker = !_appPicker;
        }, _appPicker);
        c.Line(Texts.AppsCount(apps.Count), new RectF(left, y + 18, addApp.X - left - 16, 32), Font.BodyBold, Pal.Cream);
        c.Text(Texts.AppsDesc, left, y + 62, inner, Font.Small, Pal.Stone);
        if (apps.Count > 0)
            Chips(c, "offapp:", apps, App.Display, left, chipsY, inner, 2, app => App.Change(s => s.OffIn.Remove(app)));
        y = card.Bottom + 20;

        // Words left alone: a box to add one, and chips (newest first) that remove on click.
        var words = App.KeptWords;
        string wordsDesc = Texts.WordsDesc(S.RememberUndone);
        descH = c.Measure(wordsDesc, Font.Small, inner).H;
        float fieldY = y + 62 + descH + 16;
        chipsY = fieldY + 40 + 16;
        var newest = words.Reverse().ToList();
        chipsH = newest.Count == 0 ? 0 : ChipsHeight(c, newest, inner, 3) + 16;
        card = new RectF(X0, y, CW, chipsY - y + chipsH + 6);
        Card(c, card);
        var asText = QuietButton(c, "words:edit", X0 + CW - pad, y + 18, Texts.EditAsText, App.OpenKeptWords);
        c.Line(Texts.WordCount(words.Count), new RectF(left, y + 18, asText.X - left - 16, 32), Font.BodyBold, Pal.Cream);
        c.Text(wordsDesc, left, y + 62, inner, Font.Small, Pal.Stone);
        float addW = ButtonWidth(c, Texts.AddWord) + 8;
        TryBox(c, new RectF(left, fieldY, inner - addW - 10, 40), EditUse.Word);
        Button(c, "words:add", new RectF(left + inner - addW, fieldY, addW, 40), Texts.AddWord, true, AddTypedWord);
        if (newest.Count > 0)
            Chips(c, "word:", newest, w => w, left, chipsY, inner, 3, App.RemoveKeptWord);

        if (_appPicker)
        {
            _editAt = null;   // the word box is a real window: hide it under the menu's dimmed page
            DrawAppPicker(c, addApp);
        }
    }

    /// <summary>A light button for a card's corner: clay text on a soft pill. Drawn from its right edge; returns its box.</summary>
    private static RectF QuietButton(Canvas c, string id, float right, float y, string text, Action click, bool active = false)
    {
        float w = c.Measure(text, Font.SmallBold).W + 30;
        var r = new RectF(right - w, y, w, 32);
        float hover = MathF.Max(HoverOf(id), active ? 1 : 0);
        bool down = Pressed(id);
        c.Fill(r, down ? Pal.Line : Pal.Mix(Pal.Field, 0xFF3A2A21, hover), 16);
        c.Stroke(r, Pal.Mix(Pal.Line, Pal.ClayLow, hover), 16);
        c.Centered(text, r, Font.SmallBold, Pal.Mix(Pal.ClayHi, 0xFFF6A47A, hover));
        Hotspot(id, r, click);
        FocusRing(c, id, r.Inflate(2), 18);
        return r;
    }

    // Chips: rounded labels with an ×; a click removes the item. They wrap over at most maxRows rows.
    private const float ChipH = 30, ChipGap = 6;

    private static float ChipWidth(Canvas c, string text) => MathF.Min(c.Measure(text, Font.Small).W + 40, 220);

    private static float ChipsHeight(Canvas c, IEnumerable<string> items, float w, int maxRows)
    {
        float x = 0;
        int rows = 1;
        foreach (string item in items)
        {
            float cw = ChipWidth(c, item);
            if (x > 0 && x + cw > w) { if (++rows > maxRows) { rows = maxRows; break; } x = 0; }
            x += cw + ChipGap;
        }
        return rows * ChipH + (rows - 1) * ChipGap;
    }

    private static void Chips(Canvas c, string idPrefix, IReadOnlyList<string> items, Func<string, string> label,
        float x0, float y0, float w, int maxRows, Action<string> remove)
    {
        float x = x0, y = y0;
        int row = 1;
        for (int i = 0; i < items.Count; i++)
        {
            string item = items[i], text = label(item);
            float cw = ChipWidth(c, text);
            bool last = row == maxRows;
            float room = last ? w - c.Measure(Texts.AndMore(99), Font.Small).W - 12 : w;
            if (x > x0 && x - x0 + cw > room)
            {
                if (last)
                {
                    c.Line(Texts.AndMore(items.Count - i), new RectF(x + 4, y, x0 + w - x, ChipH), Font.Small, Pal.Stone);
                    return;
                }
                row++;
                x = x0;
                y += ChipH + ChipGap;
            }
            string id = idPrefix + item;
            float hover = HoverOf(id);
            var chip = new RectF(x, y, cw, ChipH);
            c.Fill(chip, Pal.Mix(Pal.Field, Pal.Bg, hover), ChipH / 2);
            c.Stroke(chip, Pal.Mix(Pal.Line, Pal.Clay, hover), ChipH / 2);
            c.Line(text, new RectF(x + 13, y, cw - 38, ChipH), Font.Small, Pal.Text2);
            float cx = chip.Right - 15, cy = y + ChipH / 2;      // the ×
            uint xColor = Pal.Mix(Pal.Stone, Pal.ClayHi, hover);
            c.Line(cx - 3.5f, cy - 3.5f, cx + 3.5f, cy + 3.5f, xColor, 1.5f);
            c.Line(cx - 3.5f, cy + 3.5f, cx + 3.5f, cy - 3.5f, xColor, 1.5f);
            Hotspot(id, chip, () => remove(item));
            FocusRing(c, id, chip.Inflate(2), ChipH / 2 + 2);
            x += cw + ChipGap;
        }
    }

    // The app picker: a list under "+ Add app" of the apps open now, then those typed in lately.
    private static bool _appPicker;
    private static List<(string App, bool Open)> _pickerApps = [];

    private static List<(string App, bool Open)> PickerApps()
    {
        var skip = new HashSet<string>(S.OffIn, StringComparer.OrdinalIgnoreCase) { App.ExeName, "explorer.exe", "ApplicationFrameHost.exe", "TextInputHost.exe", "SystemSettings.exe" };
        var open = Win32.OpenApps().Where(a => !skip.Contains(a)).OrderBy(a => App.Display(a), StringComparer.OrdinalIgnoreCase).ToList();
        var recent = App.RecentApps.Where(a => !skip.Contains(a) && !open.Contains(a, StringComparer.OrdinalIgnoreCase));
        return open.Select(a => (a, true)).Concat(recent.Select(a => (a, false))).Take(8).ToList();
    }

    private static void DrawAppPicker(Canvas c, RectF anchor)
    {
        // Dim the page, so the menu reads as on top; a click anywhere outside closes it.
        c.Backdrop(new RectF(Side, _scroll, W - Side, H), 0x59000000);
        Hotspot("picker:out", new RectF(0, _scroll, W, H), () => _appPicker = false, focusable: false);

        const float w = 300, rowH = 42, headH = 32;
        int sections = (_pickerApps.Any(p => p.Open) ? 1 : 0) + (_pickerApps.Any(p => !p.Open) ? 1 : 0);
        float h = _pickerApps.Count == 0 ? 76 : 8 + sections * headH + _pickerApps.Count * rowH + (sections - 1) * 9 + 8;
        var box = new RectF(anchor.Right - w, anchor.Bottom + 8, w, h);
        for (int i = 4; i >= 1; i--)   // a soft shadow
            c.Fill(new RectF(box.X - i, box.Y - i + 4, box.W + 2 * i, box.H + 2 * i), (uint)(0x12 - i * 2) << 24, 14 + i);
        c.Fill(box, Pal.Card, 14);
        c.Stroke(box, 0xFF463A33, 14);
        Hotspot("picker:box", box, () => { }, focusable: false);
        if (_pickerApps.Count == 0)
        {
            c.Text(Texts.PickerEmpty, box.X + 18, box.Y + 16, w - 36, Font.Small, Pal.Text2);
            return;
        }
        float y = box.Y + 8;
        bool? section = null;
        foreach (var (app, open) in _pickerApps)
        {
            if (section != open)
            {
                if (section != null) { c.Line(box.X + 14, y + 4, box.Right - 14, y + 4, Pal.Line); y += 9; }
                section = open;
                c.Line(Caps(open ? Texts.PickerOpen : Texts.PickerRecent), new RectF(box.X + 18, y + 6, w - 36, headH - 8), Font.Label, Pal.Stone);
                y += headH;
            }
            string id = "pick:" + app, name = App.Display(app);
            var row = new RectF(box.X + 6, y, w - 12, rowH);
            float hover = HoverOf(id);
            if (hover > 0) c.Fill(row, Pal.Mix(0x00322A25, Pal.CardHover, hover), 9);
            // A letter badge for the app, in the clay of the mark.
            float cx = row.X + 12 + 14, cy = y + rowH / 2;
            c.Circle(cx, cy, 14, Pal.Mix(0xFF3A2A21, Pal.ClayLow, hover));
            c.Centered(name.Length > 0 ? name[..1].ToUpperInvariant() : "?", new RectF(cx - 14, cy - 14, 28, 28), Font.SmallBold, Pal.ClayHi);
            c.Line(name, new RectF(row.X + 52, y, w - 130, rowH), Font.Body, Pal.Cream);
            if (hover > 0.05f)
            {
                float aw = c.Measure(Texts.AddWord, Font.SmallBold).W + 4;
                c.Line(Texts.AddWord, new RectF(row.Right - 14 - aw, y, aw, rowH), Font.SmallBold, Pal.Mix(0x00EE8653, Pal.ClayHi, hover));
            }
            string chosen = app;
            Hotspot(id, row, () => { _appPicker = false; App.Change(s => s.OffIn.Add(chosen)); });
            y += rowH;
        }
    }

    // ------------------------------------------------------------------ γʹ models

    private static ModelInfo? _deleteTarget;

    /// <summary>Both choices in one place, each a drop-down list: which model reads the keyboard, and which checks Greek
    /// spelling, with the switches for spelling and for typos around it.</summary>
    private static void DrawModels(Canvas c)
    {
        float y = Header(c, Texts.ModelsTitle, Texts.ModelsSub);
        const float pad = 10, foot = 30, topH = 46, typoH = 48;
        float left = X0 + 18, right = X0 + CW - 18, w = CW - 2 * pad;

        y = Label(c, Texts.KeyboardModel, X0, y);
        Info(c, "i:keyboard", X0 + c.Measure(Caps(Texts.KeyboardModel), Font.Label).W + 16, y - 15, Texts.InfoKeyboard);
        Shown keyboard = KeyboardShown();
        float kh = SelectHeight(c, w, keyboard);
        Card(c, new RectF(X0, y, CW, pad + kh + foot));
        SelectBox(c, "sel:kb", new RectF(X0 + pad, y + pad, w, kh), keyboard, Menu.Keyboard);
        // Under the box: how the model in use is doing.
        c.Line(Models.Error is { } error ? Texts.ModelFailed(error) : Texts.ModelLoaded(App.ModelLoadMs, App.KeyMs),
            new RectF(X0 + pad + 14, y + pad + kh + 1, w - 28, foot - 2), Font.Small, Models.Error != null ? Pal.Ochre : Pal.Stone);
        y += pad + kh + foot + 16;

        y = Label(c, Texts.SpellingSection, X0, y);
        Shown speller = SpellerShown();
        float sh = SelectHeight(c, w, speller);
        Card(c, new RectF(X0, y, CW, topH + sh + 2 * pad + typoH));
        SwitchRow(c, "s:on", y, topH, Texts.Spelling, "", Texts.InfoSpelling, S.Spelling,
            () => App.Change(s => s.Spelling = !s.Spelling));
        y += topH;
        c.Line(left, y, right, y, Pal.Line);
        SelectBox(c, "sel:sp", new RectF(X0 + pad, y + pad, w, sh), speller, Menu.Spelling);
        y += sh + 2 * pad;
        c.Line(left, y, right, y, Pal.Line);
        bool typos = S.Spelling && S.TypoFix;
        SwitchRow(c, "s:typos", y, typoH, Texts.TypoFix, Texts.TypoFixDesc, Texts.InfoTypoFix, typos,
            () => App.Change(s => { s.TypoFix = !typos; if (!typos) s.Spelling = true; }));
    }

    /// <summary>A row of the spelling card with a switch; a click anywhere on it flips it.</summary>
    private static void SwitchRow(Canvas c, string id, float y, float h, string title, string desc, string info, bool on, Action flip)
    {
        var row = new RectF(X0, y, CW, h);
        float hover = HoverOf(id);
        if (hover > 0) c.Fill(row.Inflate(-1), Pal.Mix(0x00322A25, Pal.CardHover, hover), 9);
        Toggle(c, id, X0 + CW - 60, y + h / 2 - 12, on, hover);
        Hotspot(id, row, flip);
        FocusRing(c, id, row.Inflate(-2), 9);
        float nw = c.Measure(title, Font.BodyBold).W, top = desc.Length > 0 ? y + 6 : y + (h - 20) / 2;
        c.Line(title, new RectF(X0 + 18, top, MathF.Min(nw + 4, CW - 130), 20), Font.BodyBold, Pal.Cream);
        Info(c, "i:" + id, X0 + 18 + MathF.Min(nw, CW - 134) + 14, top + 10, info);
        if (desc.Length > 0) c.Line(desc, new RectF(X0 + 18, y + 26, CW - 96, 18), Font.Small, Pal.Stone);
    }

    /// <summary>A small pill after a model's name; returns where the next one can start.</summary>
    private static float Tag(Canvas c, string text, float x, float y, uint color)
    {
        float w = c.Measure(Caps(text), Font.Label).W + 20;
        var r = new RectF(x, y - 1, w, 20);
        c.Fill(r, Pal.Field, 10);
        c.Stroke(r, Pal.Line, 10);
        c.Centered(Caps(text), r, Font.Label, color);
        return r.Right + 6;
    }

    // ------------------------------------------------------------------ εʹ voicetype

    /// <summary>Dictation: before its models are here, what it is and a button to get them; after, its settings.</summary>
    private static void DrawVoiceType(Canvas c)
    {
        float y = Header(c, Texts.VoiceTitle, Texts.VoiceSub);
        if (!Voice.Installed) { DrawVoiceOffer(c, y); return; }

        // On and off, the key to hold, the text while speaking.
        // While it is off, all that belongs to it is gray.
        bool gray = !S.VoiceType;
        string state = Texts.VoiceState(gray ? Voice.State.Off : Voice.Pretend == true ? Voice.State.Ready : Voice.Now);
        string keyDesc = Ui.VoiceKeyError ?? (Ui.VoiceRecording ? Texts.VoiceKeyRecording : Texts.VoiceKeyDesc);
        string key = Ui.VoiceRecording ? Texts.HotkeyPress : char.ToUpper(Texts.VoiceKey[0]) + Texts.VoiceKey[1..];
        float keyW = Math.Max(c.Measure(Texts.HotkeyPress, Font.SmallBold).W, c.Measure(key, Font.SmallBold).W) + 28, room = keyW - 32;
        const float pad = 7, gap = 8;   // tight: the whole page fits the window without scrolling
        float onH = RowHeight(c, CW, Texts.VoiceSwitch, state, pad: pad), keyH = RowHeight(c, CW, Texts.VoiceKeyTitle, keyDesc, room, pad);
        Card(c, new RectF(X0, y, CW, onH + keyH + RowHeight(c, CW, Texts.VoiceDouble, Texts.VoiceDoubleDesc, pad: pad)
            + RowHeight(c, CW, Texts.VoiceLive, Texts.VoiceLiveDesc, pad: pad) + RowHeight(c, CW, Texts.VoiceSound, "", pad: pad)));
        y += ToggleRow(c, "v:on", X0, y, CW, Texts.VoiceSwitch, state, S.VoiceType, () => App.Change(s => s.VoiceType = !s.VoiceType), true, pad: pad);
        c.Line(X0 + 18, y, X0 + CW - 18, y, Pal.Line);
        float tw = CW - 96 - room, th = c.Measure(Texts.VoiceKeyTitle, Font.BodyBold, tw).H, dh = c.Measure(keyDesc, Font.Small, tw).H + 3;
        c.Text(Texts.VoiceKeyTitle, X0 + 18, y + (keyH - th - dh) / 2, tw, Font.BodyBold, gray ? Pal.Dim : Pal.Cream);
        c.Text(keyDesc, X0 + 18, y + (keyH - th - dh) / 2 + th + 3, tw, Font.Small,
            gray ? Pal.Dim : Ui.VoiceKeyError != null ? Pal.Ochre : Ui.VoiceRecording ? Pal.ClayHi : Pal.Stone);
        var cap = new RectF(X0 + CW - 18 - keyW, y + keyH / 2 - 15, keyW, 30);
        if (gray)
        {
            c.Stroke(cap, Pal.Line, 8);
            c.Centered(key, cap, Font.SmallBold, Pal.Dim);
        }
        else Keycap(c, Ui.VoiceKeyId, cap, key, Ui.VoiceRecording, true,
            () => { if (Ui.VoiceRecording) Ui.StopRecording(); else Ui.StartVoiceRecording(); });
        y += keyH;
        y += ToggleRow(c, "v:double", X0, y, CW, Texts.VoiceDouble, Texts.VoiceDoubleDesc, S.VoiceDouble, () => App.Change(s => s.VoiceDouble = !s.VoiceDouble), false, gray: gray, pad: pad);
        y += ToggleRow(c, "v:live", X0, y, CW, Texts.VoiceLive, Texts.VoiceLiveDesc, S.VoiceLive, () => App.Change(s => s.VoiceLive = !s.VoiceLive), false, gray: gray, pad: pad);
        y += ToggleRow(c, "v:sound", X0, y, CW, Texts.VoiceSound, "", S.VoiceSound, () => App.Change(s => s.VoiceSound = !s.VoiceSound), false, gray: gray, pad: pad) + gap;

        y = Label(c, Texts.VoiceLanguage, X0, y);
        Segmented(c, "v:lang", X0, y, CW, Texts.VoiceLanguages, S.VoiceLanguage, k => App.Change(s => s.VoiceLanguage = k), gray);
        y += 38 + gap;

        y = Label(c, Texts.VoiceTry, X0, y);
        var box = new RectF(X0, y, CW, 38);
        if (gray)
        {
            c.Stroke(box, Pal.Line, 9);
            c.Line(Texts.VoiceTryOff, new RectF(box.X + 14, box.Y, box.W - 28, box.H), Font.Small, Pal.Stone);
        }
        else TryBox(c, box);
        y += 38 + gap;

        // The models: how large, whose they are, where they lie, and a way to remove them.
        var files = new RectF(X0, y, CW, 48);
        Card(c, files);
        float dw = c.Measure(Texts.VoiceDelete, Font.SmallBold).W + 30, fw = c.Measure(Texts.OpenFolder, Font.SmallBold).W + 52;
        var delete = new RectF(files.Right - 12 - dw, y + 8, dw, 32);
        var folder = new RectF(delete.X - 8 - fw, y + 8, fw, 32);
        float left = folder.X - X0 - 26, hover = HoverOf("v:about");
        c.Line(Texts.VoiceFiles(Voice.DiskBytes), new RectF(X0 + 18, y + 5, left, 20), Font.BodyBold, Pal.Cream);
        var about = new RectF(X0 + 18, y + 25, left, 18);
        c.Line(Texts.VoiceFilesCredit, about, Font.Small, Pal.Mix(Pal.Stone, Pal.ClayHi, hover));
        Hotspot("v:about", about, () => App.Open(Voice.AboutUrl));
        FocusRing(c, "v:about", about, 6);
        SmallButton(c, "v:folder", folder, Texts.OpenFolder, Pal.Cream, Pal.Stone, () => App.Open(Voice.Folder), FolderIcon);
        SmallButton(c, "v:delete", delete, Texts.VoiceDelete, 0xFFF08A74, Pal.Close,
            () => { _dialog = Dialog.ConfirmDeleteVoice; _focus = "dlg:cancel"; Refresh(); });
    }

    /// <summary>A small outlined button, with room for an icon left of its text.</summary>
    private static void SmallButton(Canvas c, string id, RectF r, string text, uint ink, uint edge, Action click, Action<Canvas, float, float, uint>? icon = null)
    {
        float hover = HoverOf(id);
        c.Fill(r, Pressed(id) ? Pal.Line : Pal.Mix(Pal.Field, Pal.Mix(Pal.Field, edge, 0.35f), hover), 9);
        c.Stroke(r, Pal.Mix(Pal.Mix(Pal.Line, edge, 0.55f), edge, hover), 9);
        icon?.Invoke(c, r.X + 13, r.Y + r.H / 2, ink);
        float shift = icon != null ? 22 : 0;
        c.Centered(text, new RectF(r.X + shift, r.Y, r.W - shift, r.H), Font.SmallBold, ink);
        Hotspot(id, r, click);
        FocusRing(c, id, r.Inflate(2), 10);
    }

    /// <summary>A folder, 16 wide, from its left edge and middle.</summary>
    private static void FolderIcon(Canvas c, float x, float cy, uint ink)
    {
        c.Line(x + 1, cy - 5.5f, x + 6, cy - 5.5f, ink, 1.5f);
        c.Line(x + 6, cy - 5.5f, x + 8, cy - 3.5f, ink, 1.5f);
        c.Stroke(new RectF(x, cy - 3.5f, 16, 9.5f), ink, 1.5f, 1.5f);
        c.Line(x, cy - 4.5f, x, cy, ink, 1.5f);
    }

    private static void VoiceCredit(Canvas c, float y, float w)
    {
        float hover = HoverOf("v:about");
        float h = c.Text(Texts.VoiceModels(Voice.DiskBytes), X0, y + 5, w, Font.Small, Pal.Mix(Pal.Stone, Pal.ClayHi, hover));
        var r = new RectF(X0, y + 5, w, h);
        Hotspot("v:about", r, () => App.Open(Voice.AboutUrl));
        FocusRing(c, "v:about", r, 6);
    }

    private static void DrawVoiceOffer(Canvas c, float y)
    {
        const float pad = 18, dot = 16;
        float w = CW - 2 * pad;
        string[] points = Texts.VoicePoints;
        float offerH = c.Measure(Texts.VoiceOffer, Font.Body, w).H;
        float pointsH = points.Sum(p => c.Measure(p, Font.Body, w - dot).H + 6);
        var card = new RectF(X0, y, CW, pad + 24 + offerH + 12 + pointsH + 12 + 36 + pad);
        Card(c, card);
        y += pad;
        c.Text(Texts.VoiceOfferTitle, X0 + pad, y, w, Font.H2, Pal.Cream);
        y += 26;
        y += c.Text(Texts.VoiceOffer, X0 + pad, y, w, Font.Body, Pal.Text2) + 12;
        foreach (string p in points)
        {
            c.Circle(X0 + pad + 4, y + 10, 2.5f, Pal.Clay);
            y += c.Text(p, X0 + pad + dot, y, w - dot, Font.Body, Pal.Text2) + 6;
        }
        y = card.Bottom - pad - 36;
        if (Voice.Progress is int percent)
        {
            c.Line(Texts.Downloading(percent), new RectF(X0 + pad, y, w, 22), Font.BodyBold, Pal.Cream);
            var track = new RectF(X0 + pad, y + 28, w, 4);
            c.Fill(track, Pal.OffTrack, 2);
            c.Fill(new RectF(track.X, track.Y, track.W * percent / 100f, 4), Pal.Clay, 2);
        }
        else
        {
            float next = ButtonAt(c, "v:get", X0 + pad, y, Voice.DownloadFailed ? Texts.Retry : Texts.VoiceDownload(Voice.DownloadBytes), true, () => Voice.Download());
            if (Voice.DownloadFailed) c.Line(Texts.VoiceDownloadFailed, new RectF(next + 4, y, X0 + CW - pad - next, 36), Font.Small, Pal.Ochre);
        }
        VoiceCredit(c, card.Bottom + 9, CW);
    }

    // ------------------------------------------------------------------ ζʹ developer

    private static void DrawDeveloper(Canvas c)
    {
        float y = Header(c, Texts.DevTitle, Texts.DevSub);
        float th0 = c.Measure(Texts.DevNothing, Font.Body, CW - 36).H;
        Card(c, new RectF(X0, y, CW, th0 + 32));
        c.Text(Texts.DevNothing, X0 + 18, y + 16, CW - 36, Font.Body, Pal.Text2);
        y += th0 + 32 + 20;

        float w = ButtonWidth(c, Texts.HideDeveloper);
        Button(c, "d:hide", new RectF(X0 + CW - w, y, w, 36), Texts.HideDeveloper, false, () =>
        {
            SetDevFeatures(false);
            App.Change(s => s.Developer = false);
            Go(Page.About);
        });
        float th = c.Measure(Texts.HideDeveloperHint, Font.Small, CW - w - 24).H;
        c.Text(Texts.HideDeveloperHint, X0, y + (36 - th) / 2, CW - w - 24, Font.Small, Pal.Stone);
    }

    /// <summary>Developer features (test models and experiments) on or off. Hiding the tab switches them off.</summary>
    private static void SetDevFeatures(bool on)
    {
        App.Change(s => s.DevFeatures = on);
    }

    // ------------------------------------------------------------------ στʹ about

    // The hidden switch: 7 clicks on the version line, each within 2 seconds of the last. Every click flashes the line,
    // and from the third one it says how many are left.
    private const int VersionClicksNeeded = 7, VersionClickGap = 2000, VersionFlash = 450;
    private static int _versionClicks;
    private static long _versionClickAt = long.MinValue / 2;

    private static void VersionClicked()
    {
        long now = Environment.TickCount64;
        _versionClicks = now - _versionClickAt < VersionClickGap ? _versionClicks + 1 : 1;
        _versionClickAt = now;
        if (_versionClicks < VersionClicksNeeded) return;
        _versionClicks = 0;
        // Unlocking shows the Developer tab, with its features still off; doing it again hides the tab.
        SetDevFeatures(false);
        App.Change(s => s.Developer = !s.Developer);
        Refresh();
    }

    private static void DrawAbout(Canvas c)
    {
        float cx = X0 + CW / 2;
        Mark(c, cx - 36, 28, 72, IconArt.On, 0);
        c.Text(Texts.Name, X0, 106, CW, Font.Hero, Pal.Cream, Align.Center);
        string version = Texts.VersionLine(App.Version);
        // Developer mode: 7 clicks on the version line switch it on or off.
        float vw = c.Measure(version, Font.Small).W;
        long since = Environment.TickCount64 - _versionClickAt;
        bool down = Pressed("about:version");
        float flash = down ? 1 : since < VersionFlash ? 1 - since / (float)VersionFlash : 0;
        var pill = new RectF(cx - vw / 2 - 12, 145, vw + 24, 22);
        if (flash > 0) c.Fill(pill, ((uint)(flash * 0x70) << 24) | (Pal.Clay & 0xFFFFFF), 11);
        c.Text(version, X0, down ? 149 : 148, CW, Font.Small, Pal.Mix(Pal.Stone, Pal.Cream, flash), Align.Center);
        Hotspot("about:version", pill, VersionClicked, focusable: false);
        // While the clicks are being counted, the line under it says how far they are.
        bool counting = since < VersionClickGap;
        if (counting) _animating = true;   // keeps drawing until the flash and the count are gone
        if (counting && _versionClicks >= 3)
            c.Text(Texts.ClicksLeft(VersionClicksNeeded - _versionClicks, S.Developer), X0, 170, CW, Font.Body, Pal.ClayHi, Align.Center);
        else if (counting && _versionClicks == 0 && !S.Developer)
            c.Text(Texts.DeveloperOff, X0, 170, CW, Font.Body, Pal.ClayHi, Align.Center);
        else c.Text(Texts.Tagline, X0, 170, CW, Font.Body, Pal.Text2, Align.Center);
        if (S.Developer && !(counting && _versionClicks >= 3)) c.Text(Texts.DeveloperOn, X0, 192, CW, Font.Small, Pal.ClayHi, Align.Center);

        var state = Updater.Now;
        string update = state switch
        {
            Updater.State.Checking => Texts.Checking,
            Updater.State.Available => Texts.UpdateTo(Updater.Latest),
            Updater.State.Downloading => Texts.Downloading(Updater.Percent),
            Updater.State.Restarting => Texts.Restarting,
            Updater.State.UpToDate => Texts.UpToDate,   // the answer to a check, in the button itself for a moment
            _ => Texts.Updates,
        };
        bool busy = state is Updater.State.Checking or Updater.State.Downloading or Updater.State.Restarting;
        string[] labels = [Texts.GitHubPage, update, Texts.Report];
        Action[] actions =
        [
            () => App.Open(App.RepoUrl),
            () =>
            {
                if (Updater.Now == Updater.State.Available) Updater.Install();
                else if (!busy) Updater.Check(manual: true);
            },
            () => App.Open(App.RepoUrl + "/issues/new"),
        ];
        // The update button keeps one width while its text changes, so the row does not jump.
        float updW = new[] { Texts.Updates, Texts.UpdateTo("0.00.0"), Texts.Downloading(100), Texts.Checking, Texts.UpToDate }.Max(l => ButtonWidth(c, l));
        float[] widths = [ButtonWidth(c, labels[0]), updW, ButtonWidth(c, labels[2])];
        // One row if the three fit; if not (long translations, large fonts), the update button gets its own row.
        int[][] lines = widths.Sum() + 20 <= CW ? [[0, 1, 2]] : [[1], [0, 2]];
        float by = S.Developer ? 220 : 204;
        foreach (int[] line in lines)
        {
            float bx = cx - (line.Sum(i => widths[i]) + 10 * (line.Length - 1)) / 2;
            foreach (int i in line)
            {
                Button(c, "about:" + i, new RectF(bx, by, widths[i], 36), labels[i], i == 1 && !busy && state != Updater.State.UpToDate, actions[i]);
                if (i == 1 && state == Updater.State.Downloading)   // progress along the button's bottom edge
                    c.Fill(new RectF(bx + 6, by + 31, (widths[i] - 12) * Updater.Percent / 100f, 2.5f), Pal.Clay, 1.25f);
                bx += widths[i] + 10;
            }
            by += 44;
        }
        by -= 2;
        by += c.Text(Updater.FetchingSetup ? Texts.SetupOpens : Updater.SetupMissing ? Texts.NoSetupYet : Texts.UpdateStatus(state, Updater.Latest), X0, by, CW, Font.Small,
            state is Updater.State.Available ? Pal.ClayHi : state is Updater.State.Failed ? Pal.Ochre : Pal.Stone, Align.Center);

        float y = by + 10;
        (string Label, string Value, string? Link)[] rows =
        [
            (Texts.MadeBy, "Joji228", "https://github.com/Joji228"),
            (Texts.TheMark, Texts.TheMarkValue, null),
            (Texts.YourSettings, @"%AppData%\GreekAIFlow", Settings.Folder),
        ];
        // A value too long for one line wraps, and its row grows.
        const float valueX = 150;
        float valueW = CW - valueX - 50;
        float[] rowH = rows.Select(row => Math.Max(42, c.Measure(row.Value, Font.BodyBold, valueW).H + 18)).ToArray();
        var card = new RectF(X0, y, CW, rowH.Sum());
        Card(c, card);
        float ry = y;
        for (int i = 0; i < rows.Length; i++)
        {
            var (label, value, link) = rows[i];
            var r = new RectF(X0, ry, CW, rowH[i]);
            ry += rowH[i];
            string id = "aboutrow:" + i;
            float hover = link != null ? HoverOf(id) : 0;
            if (hover > 0) c.Fill(r.Inflate(-1), Pal.Mix(0x00322A25, Pal.CardHover, hover), 11);
            if (i > 0) c.Line(X0 + 18, r.Y, X0 + CW - 18, r.Y, Pal.Line);
            c.Line(label, new RectF(X0 + 18, r.Y, valueX - 22, r.H), Font.Small, Pal.Stone);
            float vh = c.Measure(value, Font.BodyBold, valueW).H;
            c.Text(value, X0 + valueX, r.Y + (r.H - vh) / 2, valueW, Font.BodyBold, link != null ? Pal.Mix(Pal.Cream, Pal.ClayHi, hover) : Pal.Cream);
            if (link != null)
            {
                LinkArrow(c, X0 + CW - 32, r.Y + r.H / 2 - 4, Pal.Mix(Pal.Stone, Pal.Clay, hover));
                Hotspot(id, r, () => App.Open(link));
                FocusRing(c, id, r.Inflate(-2), 10);
            }
        }

        // uninstall, last and quiet
        float uy = card.Bottom + 12;
        float uw = ButtonWidth(c, Texts.Uninstall);
        // a portable copy is also offered the setup
        float iw = Setup.IsThis ? 0 : ButtonWidth(c, Texts.InstallHere) + 10;
        string hint = Setup.IsThis ? Texts.UninstallInstalledHint : Texts.PortableHint;
        float hh = c.Measure(hint, Font.Small, CW - uw - iw - 24).H;
        c.Text(hint, X0, uy + (36 - hh) / 2, CW - uw - iw - 24, Font.Small, Pal.Stone);
        if (!Setup.IsThis)
            Button(c, "install", new RectF(X0 + CW - uw - iw, uy, iw - 10, 36), Texts.InstallHere, false, Updater.InstallOnThisPc);
        Button(c, "uninstall", new RectF(X0 + CW - uw, uy, uw, 36), Texts.Uninstall, false, () =>
        {
            if (Setup.IsThis) Setup.Uninstall();   // Windows' own, as from Installed apps
            else { _dialog = Dialog.ConfirmUninstall; _focus = "dlg:cancel"; Refresh(); }
        });
    }

    /// <summary>Asks before uninstalling, then says it is done. Drawn over the page, which is dimmed.</summary>
    private static void DrawDialog(Canvas c)
    {
        c.Fill(new RectF(0, 0, W, H), 0xC0100C0A);
        const float dw = 460;
        bool models = _dialog is Dialog.ConfirmKeepOne or Dialog.ConfirmDelete or Dialog.ConfirmDeleteVoice;
        bool confirm = _dialog == Dialog.ConfirmUninstall || models;
        string title = _dialog switch
        {
            Dialog.ConfirmKeepOne => Texts.KeepOneTitle,
            Dialog.ConfirmDelete => Texts.DeleteTitle(_deleteTarget?.Name ?? ""),
            Dialog.ConfirmDeleteVoice => Texts.VoiceDeleteTitle,
            Dialog.ConfirmUninstall => Texts.UninstallTitle,
            Dialog.NewerModel => Texts.NewerModelTitle,
            _ => _removedOk ? Texts.RemovedTitle : Texts.RemovedPartlyTitle,
        };
        string body = _dialog switch
        {
            Dialog.ConfirmKeepOne => Texts.KeepOneBody(Models.Others().Select(m => m.Name), Models.Current.Name),
            Dialog.ConfirmDelete => Texts.DeleteOwnBody,
            Dialog.ConfirmDeleteVoice => Texts.VoiceDeleteBody,
            Dialog.ConfirmUninstall => Texts.UninstallBody(App.ExeName),
            Dialog.NewerModel => Texts.NewerModelBody(_offer!.New.Name, _offer.Old.Name, _offer.Why()),
            _ => Texts.RemovedBody(App.ExeName),
        };
        string[] paragraphs = body.Split("\n\n");
        float th = c.Measure(title, Font.H2, dw - 56).H, bh = paragraphs.Sum(p => c.Measure(p, Font.Body, dw - 56).H + 10) - 10;
        float dh = 28 + th + 12 + bh + 28 + 36 + 24;
        var box = new RectF((W - dw) / 2, (H - dh) / 2, dw, dh);
        c.Fill(box, Pal.Card, 14);
        c.Stroke(box, confirm ? 0x99C4452B : Pal.Line, 14);
        float y = box.Y + 28;
        y += c.Text(title, box.X + 28, y, dw - 56, Font.H2, Pal.Cream) + 12;
        foreach (string p in paragraphs) y += c.Text(p, box.X + 28, y, dw - 56, Font.Body, Pal.Text2) + 10;
        float by = box.Bottom - 24 - 36;
        if (confirm)
        {
            string yes = models ? Texts.Delete : Texts.UninstallConfirm;
            float uw = ButtonWidth(c, yes), cw = ButtonWidth(c, Texts.Cancel);
            Button(c, "dlg:uninstall", new RectF(box.Right - 28 - uw, by, uw, 36), yes, false, () =>
            {
                if (_dialog == Dialog.ConfirmKeepOne) { Models.KeepOnlyCurrent(); _dialog = Dialog.None; }
                else if (_dialog == Dialog.ConfirmDeleteVoice) { Voice.Delete(); _dialog = Dialog.None; }
                else if (_dialog == Dialog.ConfirmDelete) { if (_deleteTarget != null) Models.Delete(_deleteTarget); _deleteTarget = null; _dialog = Dialog.None; }
                else
                {
                    _removedOk = App.Uninstall();
                    _dialog = Dialog.Removed;
                    _focus = "dlg:close";
                }
                Refresh();
            }, danger: true);
            Button(c, "dlg:cancel", new RectF(box.Right - 28 - uw - 10 - cw, by, cw, 36), Texts.Cancel, false, () => { _dialog = Dialog.None; Refresh(); });
        }
        else if (_dialog == Dialog.NewerModel)
        {
            string get = Texts.DownloadSize(_offer!.New.Bytes);
            float gw = ButtonWidth(c, get), kw = ButtonWidth(c, Texts.KeepOld);
            Button(c, "dlg:get", new RectF(box.Right - 28 - gw, by, gw, 36), get, true, () =>
            {
                Models.Replace(_offer!);
                _dialog = Dialog.None;
                Go(Page.Models);   // where the download shows
            });
            Button(c, "dlg:keep", new RectF(box.Right - 28 - gw - 10 - kw, by, kw, 36), Texts.KeepOld, false, () =>
            {
                _dialog = Dialog.None;
                App.Change(s => s.Declined.Add(_offer!.New.Id));
                Refresh();
            });
        }
        else
        {
            float w = ButtonWidth(c, Texts.CloseApp);
            Button(c, "dlg:close", new RectF(box.Right - 28 - w, by, w, 36), Texts.CloseApp, true, Close);
        }
    }

    // ------------------------------------------------------------------ welcome

    private const float WelcomeSide = 300, WX = WelcomeSide + 44, WW = W - WX - 44;

    private static void DrawWelcome(Canvas c)
    {
        c.Fill(new RectF(0, 0, WelcomeSide, H), Pal.Side);
        c.Line(WelcomeSide - 0.5f, 0, WelcomeSide - 0.5f, H, 0xFF2A231F);
        Mark(c, WelcomeSide / 2 - 44, 62, 88, IconArt.On, 0);
        c.Text(Texts.Name, 0, 166, WelcomeSide, Font.H2, Pal.Cream, Align.Center);
        c.Text(Texts.TaglineShort, 30, 190, WelcomeSide - 60, Font.Small, Pal.Stone, Align.Center);

        LanguageSwitch(c, 40, H - 40 - 34, WelcomeSide - 80);
        string[] steps = Texts.WelcomeSteps;
        float y = 238;
        for (int i = 0; i < steps.Length; i++)
        {
            bool done = i < _step, now = i == _step;
            float cx = 64, cy = y + 18;
            if (done) { c.Circle(cx, cy, 13, Pal.Clay); Check(c, cx, cy, Pal.Ink); }
            else
            {
                c.Ring(cx, cy, 12.5f, now ? Pal.Clay : Pal.Line, 1.5f);
                c.Centered(Numerals[i].TrimEnd('ʹ'), new RectF(cx - 13, cy - 13, 26, 26), Font.SmallBold, now ? Pal.Clay : Pal.Stone);
            }
            if (i < steps.Length - 1) c.Line(cx, cy + 16, cx, cy + 26, i < _step ? Pal.Clay : Pal.Line, 1.5f);
            c.Line(steps[i], new RectF(92, y, WelcomeSide - 110, 36), now ? Font.BodyBold : Font.Body, now ? Pal.Cream : done ? Pal.Text2 : Pal.Stone);
            y += 42;
        }

        y = 64;
        bool later = false;   // this step offers something that is not set up yet: moving on is "Skip"
        switch (_step)
        {
            case 0:
                y += c.Text(Texts.WelcomeTitle, WX, y, WW, Font.Title, Pal.Cream) + 10;
                y += c.Text(Texts.WelcomeBody, WX, y, WW, Font.Body, Pal.Text2) + 28;
                foreach (var (title, desc) in Texts.WelcomePoints)
                {
                    c.Fill(new RectF(WX, y + 4, 10, 10), Pal.Clay, 2);
                    y += c.Text(title, WX + 26, y, WW - 26, Font.BodyBold, Pal.Cream) + 4;
                    y += c.Text(desc, WX + 26, y, WW - 26, Font.Small, Pal.Stone) + 20;
                }
                y -= 20;
                break;
            case 1:
            {
                y += c.Text(Texts.KeyboardsTitle, WX, y, WW, Font.Title, Pal.Cream) + 10;
                y += c.Text(Texts.KeyboardsBody, WX, y, WW, Font.Body, Pal.Text2) + 26;
                (string Name, bool Found)[] kbs = [(Texts.GreekKeyboard, App.Keyboards.HasGreek), (Texts.EnglishKeyboard, App.Keyboards.HasEnglish)];
                Card(c, new RectF(WX, y, WW, 2 * 58));
                for (int i = 0; i < 2; i++)
                {
                    float ry = y + i * 58;
                    if (i > 0) c.Line(WX + 18, ry, WX + WW - 18, ry, Pal.Line);
                    if (kbs[i].Found) { c.Circle(WX + 32, ry + 29, 12, Pal.Clay); Check(c, WX + 32, ry + 29, Pal.Ink); }
                    else { c.Circle(WX + 32, ry + 29, 12, Pal.Ochre); c.Centered("!", new RectF(WX + 20, ry + 17, 24, 24), Font.BodyBold, Pal.Ink); }
                    c.Line(kbs[i].Name, new RectF(WX + 56, ry, WW - 200, 58), Font.BodyBold, Pal.Cream);
                    c.Line(kbs[i].Found ? Texts.Found : Texts.Missing, new RectF(WX + WW - 150, ry, 132, 58), Font.Small, kbs[i].Found ? Pal.Stone : Pal.Ochre);
                }
                y += 2 * 58 + 20;
                if (App.Keyboards.HasGreek && App.Keyboards.HasEnglish) y += c.Text(Texts.KeyboardsOk, WX, y, WW, Font.Small, Pal.Text2);
                else
                {
                    y += c.Text(Texts.KeyboardsFix, WX, y, WW, Font.Small, Pal.Text2) + 14;
                    float bx = ButtonAt(c, "kb:settings", WX, y, Texts.OpenLanguageSettings, false, () => App.Open("ms-settings:regionlanguage"));
                    ButtonAt(c, "kb:again", bx, y, Texts.CheckAgain, false, () => App.Keyboards.Refresh());
                    y += 36;
                }
                break;
            }
            case 2:
                (y, later) = WelcomeSpelling(c, y);
                break;
            case 3:
                (y, later) = WelcomeDictation(c, y);
                break;
            case 4:
            {
                y += c.Text(Texts.ChoicesTitle, WX, y, WW, Font.Title, Pal.Cream) + 10;
                y += c.Text(Texts.ChoicesBody, WX, y, WW, Font.Body, Pal.Text2) + 24;
                (string Id, string Title, string Desc, bool On, Action Flip)[] rows =
                [
                    ("w:startup", Texts.Startup, Texts.StartupDesc, App.StartsWithWindows, App.FlipStartup),
                    ("w:switch", Texts.SwitchKeyboard, Texts.SwitchKeyboardDesc, S.SwitchKeyboard, () => App.Change(s => s.SwitchKeyboard = !s.SwitchKeyboard)),
                    ("w:shift", Texts.DoubleShift, Texts.DoubleShiftDesc, S.SwapOnDoubleShift, () => App.Change(s => s.SwapOnDoubleShift = !s.SwapOnDoubleShift)),
                ];
                float total = rows.Sum(r => RowHeight(c, WW, r.Title, r.Desc));
                Card(c, new RectF(WX, y, WW, total));
                for (int i = 0; i < rows.Length; i++)
                    y += ToggleRow(c, rows[i].Id, WX, y, WW, rows[i].Title, rows[i].Desc, rows[i].On, rows[i].Flip, i == 0);
                break;
            }
            case 5:
            {
                y += c.Text(Texts.TryTitle, WX, y, WW, Font.Title, Pal.Cream) + 10;
                y += c.Text(Texts.TryHint, WX, y, WW, Font.Body, Pal.Text2) + 18;
                TryBox(c, new RectF(WX, y, WW, 44));
                y += 44 + 30;
                y = Label(c, Texts.FindItTitle, WX, y);
                foreach (var (what, does) in Texts.TrayActions)
                {
                    c.Line(what, new RectF(WX, y, 150, 30), Font.BodyBold, Pal.Clay);
                    c.Line(does, new RectF(WX + 150, y, WW - 150, 30), Font.Body, Pal.Text2);
                    y += 30;
                }
                break;
            }
        }
        _welcomeBottom = y;

        // back and next
        float by = H - 40 - 36;
        if (_step > 0) ButtonAt(c, "w:back", WX, by, Texts.Back, false, () => { LeaveStep(); _step--; Refresh(); });
        string next = _step == steps.Length - 1 ? Texts.Finish : later ? Texts.Skip : Texts.Next;
        float nw = ButtonWidth(c, next) + 12;
        Button(c, "w:next", new RectF(WX + WW - nw, by, nw, 36), next, !later, () =>
        {
            LeaveStep();
            if (_step < steps.Length - 1) { _step++; Refresh(); }
            else { App.FinishWelcome(); _onboarding = false; Close(); }
        });
        c.Text(Texts.StepOf(_step + 1, steps.Length), WX, by + 10, WW - nw - 20, Font.Small, Pal.Stone, Align.Far);
        if (_step == 0) _focus ??= "w:next";
    }

    /// <summary>A key being chosen for dictation is let go when its step is left.</summary>
    private static void LeaveStep()
    {
        StopRecording();
        VoiceKeyError = null;
    }

    /// <summary>The welcome's spelling step: the model is downloaded from here, then switched.</summary>
    private static (float Bottom, bool NotSetUp) WelcomeSpelling(Canvas c, float y)
    {
        y += c.Text(Texts.SpellStepTitle, WX, y, WW, Font.Title, Pal.Cream) + 10;
        y += c.Text(Texts.SpellStepBody, WX, y, WW, Font.Body, Pal.Text2) + 18;

        var examples = Texts.SpellExamples;
        Card(c, new RectF(WX, y, WW, 2 * 34 + 12));
        for (int i = 0; i < examples.Length; i++)
        {
            float ry = y + 6 + i * 34;
            c.Line(examples[i].Typed, new RectF(WX + 18, ry, 170, 34), Font.Body, Pal.Stone);
            c.Line("→", new RectF(WX + 196, ry, 24, 34), Font.Body, Pal.Clay);
            c.Line(examples[i].Fixed, new RectF(WX + 232, ry, WW - 250, 34), Font.BodyBold, Pal.Cream);
        }
        y += 2 * 34 + 12 + 20;

        ModelInfo model = Models.Speller2;
        if (Models.SpellerReady)
        {
            bool spelling = S.Spelling && S.Spellcheck, typos = spelling && S.TypoFix;
            float h = RowHeight(c, WW, Texts.Spelling, "") + RowHeight(c, WW, Texts.TypoFix, Texts.TypoFixDesc);
            Card(c, new RectF(WX, y, WW, h));
            y += ToggleRow(c, "w:spell", WX, y, WW, Texts.Spelling, "", spelling,
                () => App.Change(s => { s.Spelling = !spelling; if (!spelling) s.Spellcheck = true; }), true);
            y += ToggleRow(c, "w:typos", WX, y, WW, Texts.TypoFix, Texts.TypoFixDesc, typos,
                () => App.Change(s => { s.TypoFix = !typos; if (!typos) s.Spelling = s.Spellcheck = true; }), false);
            return (y, false);
        }
        if (Models.Progress(model) is int percent) return (WelcomeProgress(c, y, percent), false);
        ButtonAt(c, "w:spell-get", WX, y, Models.DownloadFailed(model) ? Texts.Retry : Texts.SpellGet(model.Bytes), true, () => Models.Pick(model));
        y += 36;
        if (Models.DownloadFailed(model)) y += 10 + c.Text(Texts.VoiceDownloadFailed, WX, y + 10, WW, Font.Small, Pal.Ochre);
        return (y, true);
    }

    /// <summary>The welcome's dictation step: the speech models, the switch, the key and a box to talk into.</summary>
    private static (float Bottom, bool NotSetUp) WelcomeDictation(Canvas c, float y)
    {
        y += c.Text(Texts.VoiceTitle, WX, y, WW, Font.Title, Pal.Cream) + 10;
        y += c.Text(Texts.DictStepBody, WX, y, WW, Font.Body, Pal.Text2) + 18;
        if (!Voice.Installed)
        {
            if (Voice.Progress is int percent) return (WelcomeProgress(c, y, percent), false);
            ButtonAt(c, "w:voice-get", WX, y, Voice.DownloadFailed ? Texts.Retry : Texts.DictGet(Voice.DownloadBytes), true, () => Voice.Download(thenOn: true));
            y += 36 + 12;
            y += c.Text(Voice.DownloadFailed ? Texts.VoiceDownloadFailed : Texts.DictMemory, WX, y, WW, Font.Small,
                Voice.DownloadFailed ? Pal.Ochre : Pal.Stone);
            return (y, true);
        }
        bool gray = !S.VoiceType;
        string state = Texts.VoiceState(gray ? Voice.State.Off : Voice.Pretend == true ? Voice.State.Ready : Voice.Now);
        string keyDesc = VoiceKeyError ?? (VoiceRecording ? Texts.VoiceKeyRecording : Texts.VoiceKeyDesc);
        string key = VoiceRecording ? Texts.HotkeyPress : char.ToUpper(Texts.VoiceKey[0]) + Texts.VoiceKey[1..];
        float keyW = Math.Max(c.Measure(Texts.HotkeyPress, Font.SmallBold).W, c.Measure(key, Font.SmallBold).W) + 28, room = keyW - 32;
        float onH = RowHeight(c, WW, Texts.VoiceSwitch, state, pad: 9), keyH = RowHeight(c, WW, Texts.VoiceKeyTitle, keyDesc, room, 9);
        Card(c, new RectF(WX, y, WW, onH + keyH));
        y += ToggleRow(c, "w:voice", WX, y, WW, Texts.VoiceSwitch, state, S.VoiceType, () => App.Change(s => s.VoiceType = !s.VoiceType), true, pad: 9);
        c.Line(WX + 18, y, WX + WW - 18, y, Pal.Line);
        float tw = WW - 96 - room, th = c.Measure(Texts.VoiceKeyTitle, Font.BodyBold, tw).H, dh = c.Measure(keyDesc, Font.Small, tw).H + 3;
        c.Text(Texts.VoiceKeyTitle, WX + 18, y + (keyH - th - dh) / 2, tw, Font.BodyBold, gray ? Pal.Dim : Pal.Cream);
        c.Text(keyDesc, WX + 18, y + (keyH - th - dh) / 2 + th + 3, tw, Font.Small,
            gray ? Pal.Dim : VoiceKeyError != null ? Pal.Ochre : VoiceRecording ? Pal.ClayHi : Pal.Stone);
        var cap = new RectF(WX + WW - 18 - keyW, y + keyH / 2 - 15, keyW, 30);
        if (gray)
        {
            c.Stroke(cap, Pal.Line, 8);
            c.Centered(key, cap, Font.SmallBold, Pal.Dim);
        }
        else Keycap(c, VoiceKeyId, cap, key, VoiceRecording, true, () => { if (VoiceRecording) StopRecording(); else StartVoiceRecording(); });
        y += keyH + 16;
        if (gray) return (y - 16, false);
        y = Label(c, Texts.VoiceTry, WX, y);
        TryBox(c, new RectF(WX, y, WW, 38));
        return (y + 38, false);
    }

    private static float WelcomeProgress(Canvas c, float y, int percent)
    {
        c.Line(Texts.Downloading(percent), new RectF(WX, y, WW, 22), Font.BodyBold, Pal.Cream);
        var track = new RectF(WX, y + 28, WW, 4);
        c.Fill(track, Pal.OffTrack, 2);
        c.Fill(new RectF(track.X, track.Y, track.W * percent / 100f, 4), Pal.Clay, 2);
        y += 42;
        return y + c.Text(Texts.KeepGoing, WX, y, WW, Font.Small, Pal.Stone);
    }

    /// <summary>A small "opens elsewhere" arrow, drawn (fonts may lack ↗).</summary>
    private static void LinkArrow(Canvas c, float x, float y, uint color)
    {
        c.Line(x, y + 8, x + 8, y, color, 1.5f);
        c.Line(x + 2.5f, y, x + 8, y, color, 1.5f);
        c.Line(x + 8, y, x + 8, y + 5.5f, color, 1.5f);
    }

    private static void Check(Canvas c, float cx, float cy, uint color)
    {
        c.Line(cx - 5, cy + 0.5f, cx - 1.5f, cy + 4, color, 2);
        c.Line(cx - 1.5f, cy + 4, cx + 5.5f, cy - 4, color, 2);
    }
}
