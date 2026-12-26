using static GreekAIFlow.App.Gdip;

namespace GreekAIFlow.App;

/// <summary>What the window shows: the side bar, each page and the welcome steps.</summary>
internal static partial class Ui
{
    private const float X0 = Side + 36, CW = W - X0 - 36;
    private static readonly string[] Numerals = ["αʹ", "βʹ", "γʹ", "δʹ", "εʹ", "στʹ"];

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
            // The value stays on one line: a long one ("Epsilon 1.1 Spellcheck") is drawn smaller.
            Font vf = c.Measure(tiles[i].Value, Font.Number).W <= tw - 32 ? Font.Number : Font.H2;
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
            float hover = HoverOf(Ui.KeysId);
            bool rec = Ui.Recording;
            c.Fill(chip, rec ? Pal.Field : Pal.Mix(Pal.Field, Pal.Bg, hover), 8);
            c.Stroke(chip, rec ? Pal.Clay : Pal.Mix(Pal.Line, Pal.Stone, hover), 8);
            c.Fill(new RectF(chip.X + 1, chip.Bottom - 4, chip.W - 2, 3), rec ? Pal.ClayLow : Pal.Line, 2);   // the keycap's edge
            c.Centered(KeysText, new RectF(chip.X, chip.Y, chip.W, chip.H - 2), Font.SmallBold,
                rec ? Pal.ClayHi : S.Hotkey ? Pal.Cream : Pal.Stone);
            Hotspot(Ui.KeysId, chip, () => { if (Ui.Recording) Ui.StopRecording(); else Ui.StartRecording(); });
            FocusRing(c, Ui.KeysId, chip.Inflate(2), 9);
            return;
        }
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

    /// <summary>Both models in one place: which one reads the keyboard, and spelling with its own models.</summary>
    private static void DrawModels(Canvas c)
    {
        float y = Header(c, Texts.ModelsTitle, Texts.ModelsSub);
        const float pad = 18;
        float left = X0 + pad, inner = CW - 2 * pad;

        y = Label(c, Texts.KeyboardModel, X0, y);
        Info(c, "i:keyboard", X0 + c.Measure(Caps(Texts.KeyboardModel), Font.Label).W + 16, y - 15, Texts.InfoKeyboard);
        // Every model is listed (the page scrolls when they do not fit), so one not downloaded yet stays reachable.
        var all = Models.All();
        const float rowH = 48, footH = 42;
        var card = new RectF(X0, y, CW, all.Count * rowH + footH);
        Card(c, card);
        float ry = y;
        for (int i = 0; i < all.Count; i++)
        {
            if (i > 0) c.Line(left, ry, card.Right - pad, ry, Pal.Line);
            DrawModelRow(c, all[i], left, ry, inner);
            ry += rowH;
        }
        // Under the list: how the model in use is doing, and the folder buttons.
        c.Line(left, ry, card.Right - pad, ry, Pal.Line);
        var folder = QuietButton(c, "models:folder", card.Right - pad, ry + 5, Texts.OpenFolder, () => App.Open(Models.Folder));
        float footRight = folder.X;
        if (Models.Others().Count > 0)
            footRight = QuietButton(c, "models:keep", folder.X - 8, ry + 5, Texts.KeepOnly, () => { _dialog = Dialog.ConfirmKeepOne; _focus = "dlg:cancel"; Refresh(); }).X;
        string foot = Models.Error is { } error ? Texts.ModelFailed(error) : Texts.ModelLoaded(App.ModelLoadMs, App.KeyMs);
        c.Line(foot, new RectF(left, ry, footRight - left - 10, footH), Font.Small, Models.Error != null ? Pal.Ochre : Pal.Stone);
        y = card.Bottom + 16;

        y = Label(c, Texts.SpellingSection, X0, y);
        SpellingCard(c, y);
    }

    /// <summary>
    /// Greek spelling, in one card: the switch for it, the two spellcheck models (one in use, or none), and the typo
    /// search. Each has an ⓘ that says what it does.
    /// </summary>
    private static void SpellingCard(Canvas c, float y)
    {
        const float pad = 18, topH = 46, rowH = 48;
        float left = X0 + pad, right = X0 + CW - pad;
        var one = Models.SpellerHere ?? Models.Speller;   // the first model counts until the improved one has replaced it
        ModelInfo? active = S.Spelling && S.Spellcheck ? Models.ActiveSpeller : null;
        string status1 = SpellerStatus(Models.Speller), status2 = SpellerStatus(Models.Speller2);
        float h1 = SpellerRowHeight(c, Models.Speller, status1.Length > 0 ? status1 : Texts.SpellerLine, rowH);
        float h2 = SpellerRowHeight(c, Models.Speller2, status2.Length > 0 ? status2 : Texts.Speller2Line, rowH);
        Card(c, new RectF(X0, y, CW, topH + h1 + h2 + rowH));

        SwitchRow(c, "s:on", y, topH, Texts.Spelling, "", Texts.InfoSpelling, S.Spelling,
            () => App.Change(s => s.Spelling = !s.Spelling));
        y += topH;

        c.Line(left, y, right, y, Pal.Line);
        SpellerRow(c, "s:speller", y, h1, Models.Speller, one.Name, status1.Length > 0 ? status1 : Texts.SpellerLine,
            Texts.InfoSpeller, active != null && active != Models.Speller2, null, SpellerWarns(Models.Speller, status1));
        y += h1;

        c.Line(left, y, right, y, Pal.Line);
        SpellerRow(c, "s:speller2", y, h2, Models.Speller2, Models.Speller2.Name, status2.Length > 0 ? status2 : Texts.Speller2Line,
            Texts.InfoSpeller2, active == Models.Speller2, Texts.TagNew, SpellerWarns(Models.Speller2, status2));
        y += h2;

        c.Line(left, y, right, y, Pal.Line);
        bool typos = S.Spelling && S.TypoFix;
        SwitchRow(c, "s:typos", y, rowH, Texts.TypoFix, Texts.TypoFixDesc, Texts.InfoTypoFix, typos,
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

    /// <summary>What a spellcheck model's row says instead of its usual line, while there is something to say.</summary>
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

    private static float SpellerRightWidth(Canvas c, ModelInfo info)
    {
        bool installed = info == Models.Speller ? Models.SpellerHere != null : Models.Installed(info);
        bool outdated = info == Models.Speller && Models.SpellerOutdated;
        if (Models.Progress(info) != null) return installed ? 42 + 14 + 150 : 150;
        if (!installed) return ButtonWidth(c, DownloadText(info)) - 6;
        return 42 + 14 + (outdated ? ButtonWidth(c, Texts.UpdateSize(info.Bytes)) - 6 : c.Measure(Texts.Delete, Font.SmallBold).W + 30);
    }

    private static string DownloadText(ModelInfo info) => Models.DownloadFailed(info) ? Texts.TryAgain : Texts.DownloadSize(info.Bytes);

    private static float SpellerRowHeight(Canvas c, ModelInfo info, string line, float least) =>
        MathF.Max(least, 26 + c.Measure(line, Font.Small, CW - 36 - SpellerRightWidth(c, info) - 12).H + 6);

    /// <summary>
    /// A spellcheck model: download it, then a switch to use it (switching one on switches the other off) and a button
    /// to delete it.
    /// </summary>
    private static void SpellerRow(Canvas c, string id, float y, float h, ModelInfo info, string name, string line, string help, bool on, string? tag, bool warn)
    {
        bool first = info == Models.Speller, outdated = first && Models.SpellerOutdated;
        bool installed = first ? Models.SpellerHere != null : Models.Installed(info);
        int? progress = Models.Progress(info);
        float rightW = SpellerRightWidth(c, info), right = X0 + CW - 18, by = y + h / 2 - 16;
        var row = new RectF(X0, y, CW, h);
        void Bar(float end, int p)
        {
            var track = new RectF(end - 150, y + h / 2 - 2, 110, 4);
            c.Fill(track, Pal.OffTrack, 2);
            c.Fill(new RectF(track.X, track.Y, track.W * p / 100f, 4), Pal.Clay, 2);
            c.Text($"{p}%", end - 34, y + h / 2 - 9, 34, Font.SmallBold, Pal.Cream, Align.Far);
        }
        if (installed)
        {
            float hover = HoverOf(id);
            if (hover > 0) c.Fill(row.Inflate(-1), Pal.Mix(0x00322A25, Pal.CardHover, hover), 9);
            Toggle(c, id, right - 42, y + h / 2 - 12, on, hover);
            Hotspot(id, row, () => App.Change(s =>
            {
                if (on) { s.Spellcheck = false; return; }
                s.Spellcheck = true; s.Spelling = true; s.Spellcheck2 = !first;
            }));
            FocusRing(c, id, row.Inflate(-2), 9);
            float end = right - 42 - 14;
            if (progress is int p) Bar(end, p);
            else if (outdated)
            {
                float w = ButtonWidth(c, Texts.UpdateSize(info.Bytes)) - 6;
                Button(c, id + ":update", new RectF(end - w, by, w, 32), Texts.UpdateSize(info.Bytes), true, () => Models.Download(info));
            }
            else
                QuietButton(c, id + ":delete", end, by, Texts.Delete, () => Models.Delete(info));
        }
        else if (progress is int p)
            Bar(right, p);
        else
        {
            string text = DownloadText(info);
            float w = ButtonWidth(c, text) - 6;
            Button(c, id + ":get", new RectF(right - w, by, w, 32), text, false, () => Models.Download(info));
        }
        float tw = CW - 36 - rightW - 12;
        float nw = c.Measure(name, Font.BodyBold).W;
        c.Line(name, new RectF(X0 + 18, y + 6, MathF.Min(nw + 4, tw - 24), 20), Font.BodyBold, on ? Pal.ClayHi : Pal.Cream);
        float ix = X0 + 18 + MathF.Min(nw, tw - 28) + 14;
        Info(c, "i:" + id, ix, y + 16, help);
        if (outdated && ix + 80 < X0 + 18 + tw) Tag(c, Texts.TagUpdate, ix + 14, y + 7, Pal.ClayHi);
        else if (tag != null && ix + 60 < X0 + 18 + tw) Tag(c, tag, ix + 14, y + 7, Pal.ClayHi);
        c.Text(line, X0 + 18, y + 26, tw, Font.Small, warn ? Pal.Ochre : Pal.Stone);
    }

    private static void DrawModelRow(Canvas c, ModelInfo info, float x, float y, float w)
    {
        bool inUse = info == Models.Current;
        string? tag = info.BuiltIn ? Texts.TagBuiltIn : info.Custom ? Texts.TagOwn
            : info.Id == "epsilon-1.gafm" ? Texts.TagOld : null;
        float nw = c.Measure(info.Name, Font.BodyBold).W;
        c.Line(info.Name, new RectF(x, y + 5, MathF.Min(nw + 4, w - 200), 21), Font.BodyBold, inUse ? Pal.ClayHi : Pal.Cream);
        float tx = x + MathF.Min(nw + 4, w - 200) + 8;
        if (info.BuiltIn)
        {
            tx = Tag(c, Texts.TagRecommended, tx, y + 7, Pal.ClayHi);
        }
        if (tag != null) Tag(c, tag, tx, y + 7, Pal.Text2);

        // The action, at the right; the description line stops before it.
        float right = x + w, by = y + 8, left = right;
        string id = "model:" + (info.BuiltIn ? "builtin" : info.Id);
        if (inUse)
        {
            float iw = c.Measure(Texts.InUse, Font.SmallBold).W;
            c.Circle(right - iw - 12, y + 24, 4, Pal.Clay);
            c.Line(Texts.InUse, new RectF(right - iw, y, iw + 2, 48), Font.SmallBold, Pal.ClayHi);
            left = right - iw - 20;
        }
        else if (Models.Switching == info)
        {
            float lw = c.Measure(Texts.Loading, Font.SmallBold).W;
            c.Text(Texts.Loading, right - lw - 2, y + 15, lw + 2, Font.SmallBold, Pal.Text2, Align.Far);
            left = right - lw - 2;
        }
        else if (Models.Progress(info) is int p)
        {
            var track = new RectF(right - 150, y + 23, 110, 4);
            c.Fill(track, Pal.OffTrack, 2);
            c.Fill(new RectF(track.X, track.Y, track.W * p / 100f, 4), Pal.Clay, 2);
            c.Text($"{p}%", right - 34, y + 15, 34, Font.SmallBold, Pal.Cream, Align.Far);
            left = track.X;
        }
        else if (Models.Installed(info))
        {
            float uw = ButtonWidth(c, Texts.UseModel) - 6;
            Button(c, id + ":use", new RectF(right - uw, by, uw, 32), Texts.UseModel, false, () => Models.Use(info));
            left = right - uw;
            if (!info.BuiltIn)
                left = QuietButton(c, id + ":delete", right - uw - 8, by, Texts.Delete, () =>
                {
                    if (info.Custom) { _deleteTarget = info; _dialog = Dialog.ConfirmDelete; _focus = "dlg:cancel"; Refresh(); }
                    else Models.Delete(info);
                }).X;
        }
        else
        {
            string text = Models.DownloadFailed(info) ? Texts.TryAgain : Texts.DownloadSize(info.Bytes);
            float dw = ButtonWidth(c, text) - 6;
            Button(c, id + ":get", new RectF(right - dw, by, dw, 32), text, false, () => Models.Download(info));
            left = right - dw;
        }
        c.Line(Texts.ModelLine(info), new RectF(x, y + 26, Math.Max(40, left - x - 12), 18), Font.Small, Pal.Stone);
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

    // ------------------------------------------------------------------ στʹ developer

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

    // ------------------------------------------------------------------ εʹ about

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
        float updW = new[] { Texts.Updates, Texts.UpdateTo("0.00.0"), Texts.Downloading(100), Texts.Checking }.Max(l => ButtonWidth(c, l));
        float[] widths = [ButtonWidth(c, labels[0]), updW, ButtonWidth(c, labels[2])];
        // One row if the three fit; if not (long translations, large fonts), the update button gets its own row.
        int[][] lines = widths.Sum() + 20 <= CW ? [[0, 1, 2]] : [[1], [0, 2]];
        float by = S.Developer ? 220 : 204;
        foreach (int[] line in lines)
        {
            float bx = cx - (line.Sum(i => widths[i]) + 10 * (line.Length - 1)) / 2;
            foreach (int i in line)
            {
                Button(c, "about:" + i, new RectF(bx, by, widths[i], 36), labels[i], i == 1 && !busy, actions[i]);
                if (i == 1 && state == Updater.State.Downloading)   // progress along the button's bottom edge
                    c.Fill(new RectF(bx + 6, by + 31, (widths[i] - 12) * Updater.Percent / 100f, 2.5f), Pal.Clay, 1.25f);
                bx += widths[i] + 10;
            }
            by += 44;
        }
        by -= 2;
        by += c.Text(Texts.UpdateStatus(state, Updater.Latest), X0, by, CW, Font.Small,
            state is Updater.State.Available ? Pal.ClayHi : state is Updater.State.Failed ? Pal.Ochre : Pal.Stone, Align.Center);

        float y = by + 10;
        (string Label, string Value, string? Link)[] rows =
        [
            (Texts.MadeBy, "Joji228", "https://github.com/Joji228"),
            (Texts.InspiredBy, Texts.InspiredValue, "https://github.com/Joji228/GreekReFlow"),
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
        float hh = c.Measure(Texts.UninstallHint, Font.Small, CW - uw - 24).H;
        c.Text(Texts.UninstallHint, X0, uy + (36 - hh) / 2, CW - uw - 24, Font.Small, Pal.Stone);
        Button(c, "uninstall", new RectF(X0 + CW - uw, uy, uw, 36), Texts.Uninstall, false, () => { _dialog = Dialog.ConfirmUninstall; _focus = "dlg:cancel"; Refresh(); });
    }

    /// <summary>Asks before uninstalling, then says it is done. Drawn over the page, which is dimmed.</summary>
    private static void DrawDialog(Canvas c)
    {
        c.Fill(new RectF(0, 0, W, H), 0xC0100C0A);
        const float dw = 460;
        bool models = _dialog is Dialog.ConfirmKeepOne or Dialog.ConfirmDelete;
        bool confirm = _dialog == Dialog.ConfirmUninstall || models;
        string title = _dialog switch
        {
            Dialog.ConfirmKeepOne => Texts.KeepOneTitle,
            Dialog.ConfirmDelete => Texts.DeleteTitle(_deleteTarget?.Name ?? ""),
            Dialog.ConfirmUninstall => Texts.UninstallTitle,
            _ => _removedOk ? Texts.RemovedTitle : Texts.RemovedPartlyTitle,
        };
        string body = _dialog switch
        {
            Dialog.ConfirmKeepOne => Texts.KeepOneBody(Models.Others().Select(m => m.Name), Models.Current.Name),
            Dialog.ConfirmDelete => Texts.DeleteOwnBody,
            Dialog.ConfirmUninstall => Texts.UninstallBody(App.ExeName),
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
        float y = 262;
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
            if (i < steps.Length - 1) c.Line(cx, cy + 16, cx, cy + 30, i < _step ? Pal.Clay : Pal.Line, 1.5f);
            c.Line(steps[i], new RectF(92, y, WelcomeSide - 110, 36), now ? Font.BodyBold : Font.Body, now ? Pal.Cream : done ? Pal.Text2 : Pal.Stone);
            y += 46;
        }

        y = 64;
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
                if (App.Keyboards.HasGreek && App.Keyboards.HasEnglish) c.Text(Texts.KeyboardsOk, WX, y, WW, Font.Small, Pal.Text2);
                else
                {
                    y += c.Text(Texts.KeyboardsFix, WX, y, WW, Font.Small, Pal.Text2) + 14;
                    float bx = ButtonAt(c, "kb:settings", WX, y, Texts.OpenLanguageSettings, false, () => App.Open("ms-settings:regionlanguage"));
                    ButtonAt(c, "kb:again", bx, y, Texts.CheckAgain, false, () => App.Keyboards.Refresh());
                }
                break;
            }
            case 2:
            {
                y += c.Text(Texts.ChoicesTitle, WX, y, WW, Font.Title, Pal.Cream) + 10;
                y += c.Text(Texts.ChoicesBody, WX, y, WW, Font.Body, Pal.Text2) + 24;
                (string Id, string Title, string Desc, bool On, Action Flip)[] rows =
                [
                    ("w:spell", Texts.Spelling, Texts.SpellingShort, S.Spelling, () => App.Change(s => s.Spelling = !s.Spelling)),
                    ("w:startup", Texts.Startup, Texts.StartupDesc, App.StartsWithWindows, App.FlipStartup),
                    ("w:switch", Texts.SwitchKeyboard, Texts.SwitchKeyboardDesc, S.SwitchKeyboard, () => App.Change(s => s.SwitchKeyboard = !s.SwitchKeyboard)),
                ];
                float total = rows.Sum(r => RowHeight(c, WW, r.Title, r.Desc));
                Card(c, new RectF(WX, y, WW, total));
                for (int i = 0; i < rows.Length; i++)
                    y += ToggleRow(c, rows[i].Id, WX, y, WW, rows[i].Title, rows[i].Desc, rows[i].On, rows[i].Flip, i == 0);
                break;
            }
            case 3:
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

        // back and next
        float by = H - 40 - 36;
        if (_step > 0) ButtonAt(c, "w:back", WX, by, Texts.Back, false, () => { _step--; Refresh(); });
        string next = _step == steps.Length - 1 ? Texts.Finish : Texts.Next;
        float nw = ButtonWidth(c, next) + 12;
        Button(c, "w:next", new RectF(WX + WW - nw, by, nw, 36), next, true, () =>
        {
            if (_step < steps.Length - 1) { _step++; Refresh(); }
            else { App.FinishWelcome(); _onboarding = false; Close(); }
        });
        c.Text(Texts.StepOf(_step + 1, steps.Length), WX, by + 10, WW - nw - 20, Font.Small, Pal.Stone, Align.Far);
        if (_step == 0) _focus ??= "w:next";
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
