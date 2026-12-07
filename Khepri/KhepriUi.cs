using System;
using System.Collections.Generic;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Khepri
{
    /// <summary>
    /// The Khepri overlay: a draggable IMGUI window in a night-sandstone / gold theme.
    /// Four tabs of switches (stations, things around you, building, the server's slack), one row per
    /// bot with a short hint, its hotkey and a switch; options that only matter with their bot sit
    /// indented under it. Live status cards follow below. All textures are generated at runtime.
    /// </summary>
    internal sealed class KhepriUi
    {
        private const int WindowId = 0x4B485052; // "KHPR"
        private const float Width = 404f;

        // ---- palette ----
        private static readonly Color Gold = new Color32(0xE6, 0xBE, 0x63, 0xFF);
        private static readonly Color GoldDim = new Color32(0x8F, 0x71, 0x37, 0xFF);
        private static readonly Color Text = new Color32(0xF4, 0xE8, 0xCB, 0xFF);
        private static readonly Color Muted = new Color32(0xB1, 0x9F, 0x7E, 0xFF);
        private static readonly Color Hint = new Color32(0xA2, 0x91, 0x73, 0xFF);
        private static readonly Color Green = new Color32(0x7C, 0xD9, 0x8E, 0xFF);
        private static readonly Color Amber = new Color32(0xF2, 0xA7, 0x3C, 0xFF);
        private static readonly Color Red = new Color32(0xF0, 0x6A, 0x5A, 0xFF);
        private static readonly Color Nile = new Color32(0x7E, 0xB8, 0xE6, 0xFF);
        private static readonly Color Stone = new Color32(0x7B, 0x70, 0x5F, 0xFF);

        public Rect Rect = new Rect(24, 24, Width, 100);

        private BotSettings _s;
        private List<Line> _lines;
        private Line _guide;
        private bool _host, _uiMode, _uiHeld, _interactive;
        private Action<string> _log;

        private bool _init;
        private GUIStyle _window, _title, _titleShadow, _subtitle, _badge, _tabLabel, _blurb, _ghost, _rowBtn, _panel,
                         _rowLabel, _rowHint, _keycap, _caption, _card, _cardTitle, _detail, _tag, _footer, _footerHot,
                         _iconBtn, _barBg, _barFill, _trackOn, _trackOff, _trackFill, _pill, _tabSel, _tabBtn;
        private Texture2D _white, _circle, _fade, _diamond, _glow;
        private readonly List<Texture2D> _owned = new List<Texture2D>();
        private readonly Icons _icons = new Icons();
        private readonly Dictionary<Opt, float> _knob = new Dictionary<Opt, float>();
        private Tab[] _tabs;

        // ------------------------------------------------------------------ the switches

        private sealed class Opt
        {
            public string Label, Hint, Icon;
            public Func<Key> Key;
            public Func<bool> Get;
            public Action<bool> Set;
            public Opt[] Kids = new Opt[0];
            public Opt Hot(Func<Key> k) { Key = k; return this; }
            public Opt With(params Opt[] kids) { Kids = kids; return this; }
        }

        private sealed class Tab
        {
            public string Name, Icon, Blurb;
            public Opt[] Opts;
            public IEnumerable<Opt> All()
            {
                foreach (Opt o in Opts) { yield return o; foreach (Opt k in o.Kids) yield return k; }
            }
        }

        private static Opt O(string label, string hint, Func<bool> get, Action<bool> set) =>
            new Opt { Label = label, Hint = hint, Icon = Icons.For(label), Get = get, Set = set };

        private void BuildTabs()
        {
            _tabs = new[]
            {
                new Tab
                {
                    Name = "Stations", Icon = "run", Blurb = "Plays the station you stand on",
                    Opts = new[]
                    {
                        O("Run", "Treadmill and Mud Wheel", () => _s.Running, v => _s.Running = v).Hot(() => _s.RunningKey).With(
                            O("Fast ramp", "Top belt speed at once", () => _s.FastRamp, v => _s.FastRamp = v)),
                        O("Weights", "Presses in the perfect zone", () => _s.Weights, v => _s.Weights = v).Hot(() => _s.WeightsKey),
                        O("Sift", "Perfect washes, takes the chips", () => _s.Sift, v => _s.Sift = v).Hot(() => _s.SiftKey),
                        O("Scrub", "Polishes at the stone's pace", () => _s.Scrub, v => _s.Scrub = v).Hot(() => _s.ScrubKey).With(
                            O("Turbo", "Up to the server's limit", () => _s.ScrubTurbo, v => _s.ScrubTurbo = v)),
                        O("Pour", "Tea to the ratio and line", () => _s.Pour, v => _s.Pour = v).Hot(() => _s.PourKey),
                        O("Scribe", "Traces the glyph, then Finish", () => _s.Scribe, v => _s.Scribe = v).Hot(() => _s.ScribeKey).With(
                            O("Take carved", "Empties a full out-tray into your hands", () => _s.ScribeTake, v => _s.ScribeTake = v)),
                        O("Chisel", "Perfect blows, pries it out", () => _s.Chisel, v => _s.Chisel = v).Hot(() => _s.ChiselKey),
                        O("Re-enter", "Back on after a kick", () => _s.ReEnter, v => _s.ReEnter = v),
                    }
                },
                new Tab
                {
                    Name = "Around", Icon = "molds", Blurb = "Helps with what's in reach",
                    Opts = new[]
                    {
                        O("Molds", "Scoops and pours where you stand", () => _s.Mold, v => _s.Mold = v).With(
                            O("Blow", "Blows on drying molds", () => _s.MoldBlow, v => _s.MoldBlow = v),
                            O("Pick up", "Collects ready bricks", () => _s.MoldCollect, v => _s.MoldCollect = v)),
                        O("Crucible", "Holds it just above white-hot", () => _s.Crucible, v => _s.Crucible = v),
                        O("Whip", "Cracks as each boost ends", () => _s.Whip, v => _s.Whip = v),
                        O("Horn", "Sounds it when Pharaoh's ready", () => _s.Horn, v => _s.Horn = v),
                        O("Cat", "Pets Bastet as the purr ends", () => _s.Cat, v => _s.Cat = v),
                        O("Heat", "Drinks or rests when hot", () => _s.Heat, v => _s.Heat = v),
                    }
                },
                new Tab
                {
                    Name = "Build", Icon = "place", Blurb = "Puts bricks where the plan wants them",
                    Opts = new[]
                    {
                        O("Plan place", "Aim follows the guide's plan", () => _s.Place, v => _s.Place = v).Hot(() => _s.PlaceKey).With(
                            O("Strict", "Inside: the plan's kinds and counts", () => _s.PlaceStrictInside, v => _s.PlaceStrictInside = v),
                            O("Friezes only", "Frieze edges refuse plain bricks", () => _s.PlaceFriezeOnly, v => _s.PlaceFriezeOnly = v),
                            O("Gold edges", "Edges take golden bricks only", () => _s.PlaceGoldEdgeOnly, v => _s.PlaceGoldEdgeOnly = v)),
                        O("Trebuchet", "Launches when the arm is back", () => _s.Trebuchet, v => _s.Trebuchet = v),
                    }
                },
                new Tab
                {
                    Name = "Slack", Icon = "turbo", Blurb = "Up to the limits the server checks",
                    Opts = new[]
                    {
                        O("Fast place", "No client place interval", () => _s.EdgePlace, v => _s.EdgePlace = v),
                        O("Sift cap", "Washes at the server's cap", () => _s.EdgeSift, v => _s.EdgeSift = v),
                        O("XP cap", "Training XP at the server's cap", () => _s.EdgeXp, v => _s.EdgeXp = v),
                        O("Fast chisel", "Blows as fast as allowed", () => _s.EdgeChisel, v => _s.EdgeChisel = v),
                        O("Blow all", "Every drying mold in range", () => _s.EdgeBlow, v => _s.EdgeBlow = v),
                        O("Perfect tea", "100% brews, no pour game", () => _s.EdgeTea, v => _s.EdgeTea = v),
                        O("No faint", "Heat never knocks you out", () => _s.EdgeNoFaint, v => _s.EdgeNoFaint = v),
                        O("Fast scoop", "Scoops about 12% faster", () => _s.EdgeScoop, v => _s.EdgeScoop = v),
                    }
                },
            };
        }

        // ------------------------------------------------------------------ entry

        public void Draw(BotSettings s, List<Line> lines, Line guide, bool host, bool uiMode, bool uiHeld, bool interactive, Action<string> log)
        {
            _s = s; _lines = lines; _guide = guide; _host = host; _uiMode = uiMode; _uiHeld = uiHeld; _interactive = interactive; _log = log;
            Init();
            if (_tabs == null) BuildTabs();

            float scale = Mathf.Clamp(s.UiScale * Screen.height / 1080f, 0.6f, 3f);
            Matrix4x4 saved = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            Rect.width = Width;
            Rect.height = 10f;   // let the window shrink to its content (tabs differ in length)
            Rect = GUILayout.Window(WindowId, Rect, DrawWindow, GUIContent.none, _window, GUILayout.Width(Width));

            float sw = Screen.width / scale, sh = Screen.height / scale;
            Rect.x = Mathf.Clamp(Rect.x, 0f, Mathf.Max(0f, sw - Rect.width));
            Rect.y = Mathf.Clamp(Rect.y, 0f, Mathf.Max(0f, sh - 48f));

            GUI.matrix = saved;
        }

        // ------------------------------------------------------------------ window body

        private void DrawWindow(int id)
        {
            if (Event.current.type == EventType.Repaint)
                Tinted(new Color(Gold.r, Gold.g, Gold.b, 0.16f), () => GUI.DrawTexture(new Rect(0, 0, Width, 70), _glow));

            Header();
            if (!_s.Master) PausedStrip();
            Ornament(null);

            if (!_s.Collapsed)
            {
                Tabs();
                Tab tab = _tabs[Mathf.Clamp(_s.UiTab, 0, _tabs.Length - 1)];
                Toolbar(tab);
                GUILayout.BeginVertical(_panel);
                for (int i = 0; i < tab.Opts.Length; i++)
                {
                    if (i > 0) Separator();
                    Opt o = tab.Opts[i];
                    Row(o, false, true);
                    bool parentOn = o.Get();
                    foreach (Opt k in o.Kids) Row(k, true, parentOn);
                }
                GUILayout.EndVertical();
                GUILayout.Space(4);
                Ornament("LIVE");
            }

            foreach (Line line in _lines) Card(line);
            if (_guide != null) Card(_guide);   // the guide's next step, from the same snapshot the dashboard shows

            Footer();

            if (_interactive) GUI.DragWindow(new Rect(0, 0, 10000, 50));
        }

        // ------------------------------------------------------------------ header

        private void Header()
        {
            Rect r = GUILayoutUtility.GetRect(10, 44, GUILayout.ExpandWidth(true), GUILayout.Height(44));

            // right side: collapse, master switch, role badge (right to left)
            Rect collapse = new Rect(r.xMax - 24, r.y + 9, 24, 24);
            if (Clickable(collapse, _s.Collapsed ? "+" : "–", _iconBtn))
                _s.Collapsed = !_s.Collapsed;

            string key = KeyText(_s.MasterKey);
            string word = _s.Master ? "All on" : "Paused";
            float wordW = _rowLabel.CalcSize(new GUIContent(word)).x;
            float keyW = key == null ? 0f : _keycap.CalcSize(new GUIContent(key)).x + 8f;
            float masterW = 9 + 14 + 6 + wordW + 9 + keyW;
            Rect master = new Rect(collapse.x - 6 - masterW, r.y + 8, masterW, 26);
            if (Clickable(master, "", _pill))
            {
                _s.Master = !_s.Master;
                _log($"All {(_s.Master ? "ON" : "OFF")} (overlay)");
            }

            string role = _host ? "HOST" : "CLIENT";
            Vector2 rs = _badge.CalcSize(new GUIContent(role));
            Rect badge = new Rect(master.x - 8 - rs.x, r.y + 13, rs.x, 17);

            if (Event.current.type != EventType.Repaint) return;

            Color ok = _s.Master ? Green : Amber;
            GUI.DrawTexture(new Rect(r.x, r.y + 5, 34, 34), _icons.Get("scarab", Gold));
            Rect title = new Rect(r.x + 42, r.y + 2, 160, 26);
            GUI.Label(new Rect(title.x + 1, title.y + 2, title.width, title.height), "K H E P R I", _titleShadow);
            GUI.Label(title, "K H E P R I", _title);
            GUI.Label(new Rect(r.x + 43, r.y + 27, 200, 14), "the scarab keeps the work rolling", _subtitle);

            GUI.Label(badge, role, _badge);

            // master switch face
            Tinted(new Color(ok.r, ok.g, ok.b, _s.Master ? 0.28f : 0.25f), () => _trackOn.Draw(master, false, false, false, false));
            Texture2D power = _icons.Get("all", _s.Master ? Text : Amber);
            if (power != null) GUI.DrawTexture(new Rect(master.x + 9, master.y + 6, 14, 14), power);
            GUI.Label(new Rect(master.x + 29, master.y + 4, wordW + 2, 18), word, _rowLabel);
            if (key != null)
            {
                Vector2 ks = _keycap.CalcSize(new GUIContent(key));
                GUI.Label(new Rect(master.xMax - 7 - ks.x, master.y + 5, ks.x, 16), key, _keycap);
            }
        }

        private void PausedStrip()
        {
            GUILayout.Space(4);
            Rect r = GUILayoutUtility.GetRect(10, 24, GUILayout.ExpandWidth(true), GUILayout.Height(24));
            if (Event.current.type != EventType.Repaint) return;
            Tinted(new Color(Amber.r, Amber.g, Amber.b, 0.22f), () => _trackOn.Draw(r, false, false, false, false));
            string key = KeyText(_s.MasterKey);
            GUI.Label(r, $"<color=#{Hex(Amber)}><b>Every bot is paused</b></color>" + (key != null ? $"  ·  {key} resumes" : ""), _blurbCentered);
        }

        // ------------------------------------------------------------------ tabs and rows

        private void Tabs()
        {
            Rect r = GUILayoutUtility.GetRect(10, 42, GUILayout.ExpandWidth(true), GUILayout.Height(42));
            float w = r.width / _tabs.Length;
            for (int i = 0; i < _tabs.Length; i++)
            {
                Rect t = new Rect(r.x + i * w + (i > 0 ? 2 : 0), r.y, w - (i > 0 && i < _tabs.Length - 1 ? 4 : 2), r.height);
                bool sel = i == _s.UiTab;
                if (Clickable(t, "", _tabBtn) && !sel) _s.UiTab = i;
                if (Event.current.type != EventType.Repaint) continue;

                if (sel) _tabSel.Draw(t, false, false, false, false);
                Tab tab = _tabs[i];
                int on = 0, all = 0;
                foreach (Opt o in tab.All()) { all++; if (o.Get()) on++; }

                Color ink = sel ? Gold : Muted;
                Vector2 ls = _tabLabel.CalcSize(new GUIContent(tab.Name));
                float x = t.center.x - (ls.x + 18) * 0.5f;
                Texture2D icon = _icons.Get(tab.Icon, ink);
                if (icon != null) GUI.DrawTexture(new Rect(x, t.y + 8, 14, 14), icon);
                GUI.Label(new Rect(x + 18, t.y + 6, ls.x + 2, 18), $"<color=#{Hex(ink)}>{tab.Name}</color>", _tabLabel);

                // how much of the tab is on, as a slim bar
                Rect bar = new Rect(t.center.x - 26, t.y + 29, 52, 4);
                _barBg.Draw(bar, false, false, false, false);
                float f = all == 0 ? 0f : (float)on / all;
                if (f > 0f)
                    Tinted(sel ? Gold : new Color(Green.r, Green.g, Green.b, 0.7f),
                        () => _barFill.Draw(new Rect(bar.x, bar.y, Mathf.Max(4f, bar.width * f), bar.height), false, false, false, false));
            }
        }

        private void Toolbar(Tab tab)
        {
            GUILayout.Space(4);
            Rect r = GUILayoutUtility.GetRect(10, 22, GUILayout.ExpandWidth(true), GUILayout.Height(22));
            int on = 0, all = 0;
            foreach (Opt o in tab.All()) { all++; if (o.Get()) on++; }

            Rect offBtn = new Rect(r.xMax - 52, r.y + 2, 52, 18);
            Rect onBtn = new Rect(offBtn.x - 56, r.y + 2, 52, 18);
            if (Clickable(onBtn, "all on", _ghost)) SetAll(tab, true);
            if (Clickable(offBtn, "all off", _ghost)) SetAll(tab, false);

            if (Event.current.type != EventType.Repaint) return;
            GUI.Label(new Rect(r.x + 2, r.y + 3, onBtn.x - r.x - 8, 16),
                $"{tab.Blurb}  <color=#{Hex(GoldDim)}>·</color>  <color=#{Hex(Muted)}>{on} of {all} on</color>", _blurb);
        }

        private void SetAll(Tab tab, bool on)
        {
            foreach (Opt o in tab.All()) o.Set(on);
            _log($"{tab.Name}: all {(on ? "ON" : "OFF")} (overlay)");
        }

        private void Separator()
        {
            Rect r = GUILayoutUtility.GetRect(10, 1, GUILayout.ExpandWidth(true), GUILayout.Height(1));
            if (Event.current.type == EventType.Repaint)
                Tinted(new Color(Gold.r, Gold.g, Gold.b, 0.07f), () => GUI.DrawTexture(new Rect(r.x + 8, r.y, r.width - 16, 1), _white));
        }

        private void Row(Opt o, bool child, bool parentOn)
        {
            float h = child ? 26f : 32f;
            Rect r = GUILayoutUtility.GetRect(10, h, GUILayout.ExpandWidth(true), GUILayout.Height(h));
            bool on = o.Get();
            if (Clickable(r, "", _rowBtn))
            {
                o.Set(!on);
                on = !on;
                _log($"{o.Label} {(on ? "ON" : "OFF")} (overlay)");
            }
            if (Event.current.type != EventType.Repaint) return;

            float alpha = (_s.Master ? 1f : 0.55f) * (parentOn ? 1f : 0.45f);
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);

            float x = r.x + 8;
            if (child)
            {
                // a small tree branch from the parent
                Tinted(new Color(GoldDim.r, GoldDim.g, GoldDim.b, 0.55f * alpha), () =>
                {
                    GUI.DrawTexture(new Rect(x + 7, r.y - 3, 1, r.height * 0.5f + 3), _white);
                    GUI.DrawTexture(new Rect(x + 7, r.center.y, 8, 1), _white);
                });
                x += 20;
            }

            float iconSize = child ? 13f : 16f;
            Texture2D icon = _icons.Get(o.Icon, on ? Gold : Stone);
            if (icon != null) GUI.DrawTexture(new Rect(x, r.center.y - iconSize * 0.5f, iconSize, iconSize), icon);
            x += iconSize + 8;

            // the switch at the right, then the hotkey left of it
            Rect sw = new Rect(r.xMax - 8 - 32, r.center.y - 9, 32, 18);
            float right = sw.x - 8;
            string key = o.Key == null ? null : KeyText(o.Key());
            if (key != null)
            {
                Vector2 ks = _keycap.CalcSize(new GUIContent(key));
                GUI.Label(new Rect(right - ks.x, r.center.y - 8, ks.x, 16), key, _keycap);
                right -= ks.x + 8;
            }

            float hintX = r.x + 140f;               // one hint column for rows and sub-rows
            float labelW = hintX - 6f - x;
            _rowLabel.fontSize = child ? 12 : 13;
            GUI.Label(new Rect(x, r.center.y - 9, labelW, 18), $"<color=#{Hex(on ? Text : Muted)}>{o.Label}</color>", _rowLabel);
            _rowLabel.fontSize = 13;
            GUI.Label(new Rect(hintX, r.center.y - 8, Mathf.Max(0f, right - hintX), 16), o.Hint, _rowHint);

            Switch(o, sw, on, alpha);
            GUI.color = old;
        }

        private void Switch(Opt o, Rect r, bool on, float alpha)
        {
            if (!_knob.TryGetValue(o, out float k)) k = on ? 1f : 0f;
            k = Mathf.MoveTowards(k, on ? 1f : 0f, Time.unscaledDeltaTime * 7f);
            _knob[o] = k;

            _trackOff.Draw(r, false, false, false, false);
            Tinted(new Color(Green.r, Green.g, Green.b, k * alpha), () => _trackFill.Draw(r, false, false, false, false));

            float d = r.height - 8;
            float kx = Mathf.Lerp(r.x + 4, r.xMax - 4 - d, Mathf.SmoothStep(0f, 1f, k));
            Color knob = Color.Lerp(Muted, Text, k);
            knob.a = alpha;
            Tinted(knob, () => GUI.DrawTexture(new Rect(kx, r.y + 4, d, d), _circle));
        }

        // ------------------------------------------------------------------ live cards

        private void Card(Line line)
        {
            Color tone = ToneColor(line.Tone);
            GUILayout.BeginVertical(_card);

            GUILayout.BeginHorizontal();
            Texture2D icon = _icons.Get(Icons.For(line.Title), tone);
            Rect dot = GUILayoutUtility.GetRect(20, 18, GUILayout.Width(20), GUILayout.Height(18));
            if (Event.current.type == EventType.Repaint)
            {
                if (icon != null) GUI.DrawTexture(new Rect(dot.x, dot.y + 1, 15, 15), icon);
                else Tinted(tone, () => GUI.DrawTexture(new Rect(dot.x + 3, dot.y + 5, 8, 8), _circle));
            }
            GUILayout.Label(line.Title, _cardTitle, GUILayout.MaxWidth(Width - 160f));
            GUILayout.FlexibleSpace();
            Color bg = GUI.backgroundColor;
            GUI.backgroundColor = tone;
            GUILayout.Label($"<color=#{Hex(tone)}>{line.Tag ?? ToneWord(line.Tone)}</color>", _tag);
            GUI.backgroundColor = bg;
            GUILayout.EndHorizontal();

            if (!_s.Collapsed && !string.IsNullOrEmpty(line.Detail))
                GUILayout.Label(line.Detail, _detail);

            if (line.Bar >= 0f)
            {
                GUILayout.Space(4);
                Rect r = GUILayoutUtility.GetRect(10, 6, GUILayout.ExpandWidth(true), GUILayout.Height(6));
                if (Event.current.type == EventType.Repaint)
                {
                    _barBg.Draw(r, false, false, false, false);
                    float f = Mathf.Clamp01(line.Bar);
                    if (f > 0.01f)
                        Tinted(line.Title == "Heat" ? HeatColor(f) : tone,
                            () => _barFill.Draw(new Rect(r.x, r.y, Mathf.Max(6f, r.width * f), r.height), false, false, false, false));
                }
            }

            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint)
            {
                Rect c = GUILayoutUtility.GetLastRect();
                Tinted(tone, () => _barFill.Draw(new Rect(c.x + 3, c.y + 7, 3, c.height - 14), false, false, false, false));
            }
            GUILayout.Space(5);
        }

        // ------------------------------------------------------------------ footer and ornaments

        private void Footer()
        {
            GUILayout.Space(2);
            if (_uiMode)
            {
                GUILayout.Label($"{(_uiHeld ? "Mouse free while held" : "UI mode")}  ·  drag the title, click a row  ·  {(_uiHeld ? "let go" : (KeyText(_s.UiKey) ?? "UI key"))} to go back", _footerHot);
            }
            else
            {
                var items = new List<(string key, string text)>();
                void Add(Key k, string t) { string s = KeyText(k); if (s != null) items.Add((s, t)); }
                Add(_s.UiHoldKey, "hold: mouse");
                Add(_s.UiKey, "move & click");
                Add(_s.MasterKey, "pause all");
                Add(_s.OverlayKey, "hide");

                Rect r = GUILayoutUtility.GetRect(10, 20, GUILayout.ExpandWidth(true), GUILayout.Height(20));
                if (Event.current.type == EventType.Repaint && items.Count > 0)
                {
                    const float gap = 14f;
                    float total = -gap;
                    var sizes = new List<(float k, float t)>();
                    foreach (var it in items)
                    {
                        float kw = _keycap.CalcSize(new GUIContent(it.key)).x, tw = _footer.CalcSize(new GUIContent(it.text)).x;
                        sizes.Add((kw, tw));
                        total += kw + 5 + tw + gap;
                    }
                    float x = r.center.x - total * 0.5f;
                    for (int i = 0; i < items.Count; i++)
                    {
                        GUI.Label(new Rect(x, r.y + 2, sizes[i].k, 16), items[i].key, _keycap);
                        x += sizes[i].k + 5;
                        GUI.Label(new Rect(x, r.y + 3, sizes[i].t + 2, 16), items[i].text, _footer);
                        x += sizes[i].t + gap;
                    }
                }
            }
            if (!string.IsNullOrEmpty(_s.PlannerUrl))
                GUILayout.Label($"Planner  ·  {_s.PlannerUrl}  ·  {Planner.TitleOf(_s.PlannerGoal)}", _footerHot);
        }

        /// <summary>A gold rule fading out at both ends, with a diamond (or a caption) in the middle.</summary>
        private void Ornament(string caption)
        {
            GUILayout.Space(caption == null ? 5 : 2);
            float h = caption == null ? 9f : 16f;
            Rect r = GUILayoutUtility.GetRect(10, h, GUILayout.ExpandWidth(true), GUILayout.Height(h));
            if (Event.current.type == EventType.Repaint)
            {
                float cy = Mathf.Round(r.center.y);
                float mid = caption == null ? 8f : _caption.CalcSize(new GUIContent(caption)).x * 0.5f + 10f;
                Tinted(new Color(Gold.r, Gold.g, Gold.b, 0.55f), () =>
                {
                    GUI.DrawTexture(new Rect(r.x, cy, r.width * 0.5f - mid, 1), _fade);
                    GUI.DrawTexture(new Rect(r.center.x + mid, cy, r.width * 0.5f - mid, 1), _fade);
                });
                if (caption == null)
                    Tinted(Gold, () => GUI.DrawTexture(new Rect(r.center.x - 4, cy - 4, 9, 9), _diamond));
                else
                    GUI.Label(new Rect(r.center.x - mid + 10, r.y, mid * 2 - 20, h), caption, _caption);
            }
            GUILayout.Space(caption == null ? 6 : 4);
        }

        /// <summary>A button when the mouse is free; nothing to click otherwise (so a locked cursor can't press it).</summary>
        private bool Clickable(Rect r, string text, GUIStyle style)
        {
            if (_interactive) return GUI.Button(r, text, style);
            if (Event.current.type == EventType.Repaint && text.Length > 0) style.Draw(r, new GUIContent(text), false, false, false, false);
            return false;
        }

        private static void Tinted(Color c, Action draw)
        {
            Color old = GUI.color;
            GUI.color = new Color(c.r * old.r, c.g * old.g, c.b * old.b, c.a * old.a);
            draw();
            GUI.color = old;
        }

        // ------------------------------------------------------------------ helpers

        private static string KeyText(Key k) =>
            k == Key.None ? null : k == Key.LeftAlt || k == Key.RightAlt ? "Alt" : k == Key.LeftCtrl || k == Key.RightCtrl ? "Ctrl" : k == Key.LeftShift || k == Key.RightShift ? "Shift" : k.ToString();

        private static Color ToneColor(Tone t) =>
            t == Tone.Active ? Green : t == Tone.Warn ? Amber : t == Tone.Info ? Nile : Stone;

        private static string ToneWord(Tone t) =>
            t == Tone.Active ? "ACTIVE" : t == Tone.Warn ? "CHECK" : t == Tone.Info ? "INFO" : "PAUSED";

        private static Color HeatColor(float f) =>
            f < 0.6f ? Color.Lerp(Green, Amber, f / 0.6f) : Color.Lerp(Amber, Red, (f - 0.6f) / 0.4f);

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        // ------------------------------------------------------------------ styles

        private GUIStyle _blurbCentered;

        private void Init()
        {
            if (_init) return;
            _init = true;

            _white = Solid(Color.white);
            _circle = Rounded(32, 16f, Color.white, Color.white, 0f);
            _fade = Fade();
            _diamond = Diamond(18);
            _glow = Glow(128, 40);

            Texture2D win = Panel(64, 13f, new Color32(0x24, 0x1C, 0x12, 0xFF), new Color32(0x12, 0x0E, 0x0A, 0xFF),
                                  new Color(Gold.r, Gold.g, Gold.b, 0.9f), new Color(Gold.r, Gold.g, Gold.b, 0.22f));
            Texture2D panel = Rounded(24, 9f, new Color(0f, 0f, 0f, 0.22f), new Color(Gold.r, Gold.g, Gold.b, 0.12f), 1f);
            Texture2D rowHover = Rounded(16, 6f, new Color(Gold.r, Gold.g, Gold.b, 0.08f), new Color(0, 0, 0, 0), 0f);
            Texture2D tabSel = Rounded(24, 8f, new Color(Gold.r, Gold.g, Gold.b, 0.13f), new Color(Gold.r, Gold.g, Gold.b, 0.6f), 1f);
            Texture2D tabHover = Rounded(24, 8f, new Color(Gold.r, Gold.g, Gold.b, 0.06f), new Color(Gold.r, Gold.g, Gold.b, 0.2f), 1f);
            Texture2D trackOn = Rounded(18, 9f, new Color(1f, 1f, 1f, 0.9f), Color.white, 1f);
            Texture2D trackOff = Rounded(18, 9f, new Color32(0x1A, 0x15, 0x10, 0xFF), new Color(Stone.r, Stone.g, Stone.b, 0.8f), 1f);
            Texture2D card = Rounded(24, 8f, new Color(1f, 0.93f, 0.78f, 0.045f), new Color(Gold.r, Gold.g, Gold.b, 0.14f), 1f);
            Texture2D tag = Rounded(16, 6f, new Color(1f, 1f, 1f, 0.14f), new Color(1f, 1f, 1f, 0.45f), 1f);
            Texture2D badge = Rounded(16, 6f, new Color(Gold.r, Gold.g, Gold.b, 0.12f), new Color(Gold.r, Gold.g, Gold.b, 0.4f), 1f);
            Texture2D keycap = Rounded(16, 4f, new Color32(0x2C, 0x25, 0x1B, 0xFF), new Color(Gold.r, Gold.g, Gold.b, 0.32f), 1f);
            Texture2D ghost = Rounded(16, 6f, new Color(0, 0, 0, 0), new Color(Gold.r, Gold.g, Gold.b, 0.3f), 1f);
            Texture2D ghostHover = Rounded(16, 6f, new Color(Gold.r, Gold.g, Gold.b, 0.14f), new Color(Gold.r, Gold.g, Gold.b, 0.6f), 1f);
            Texture2D barBg = Rounded(8, 3f, new Color(1f, 1f, 1f, 0.08f), new Color(1f, 1f, 1f, 0.08f), 0f);
            Texture2D barFill = Rounded(8, 3f, Color.white, Color.white, 0f);
            Texture2D hover = Rounded(16, 5f, new Color(Gold.r, Gold.g, Gold.b, 0.15f), new Color(0, 0, 0, 0), 0f);

            _window = new GUIStyle { padding = new RectOffset(14, 14, 10, 10), border = new RectOffset(18, 18, 18, 18) };
            _window.normal.background = win;
            _window.onNormal.background = win; // focused window uses onNormal

            _title = Label(20, Gold, FontStyle.Bold);
            _titleShadow = Label(20, new Color(0f, 0f, 0f, 0.6f), FontStyle.Bold);
            _subtitle = Label(10, Muted, FontStyle.Italic);

            _badge = Label(10, Gold, FontStyle.Bold);
            _badge.normal.background = badge;
            _badge.border = new RectOffset(6, 6, 6, 6);
            _badge.padding = new RectOffset(7, 7, 2, 2);
            _badge.alignment = TextAnchor.MiddleCenter;

            _pill = Button(null, null);
            _tabBtn = Button(null, tabHover);
            _tabSel = new GUIStyle { border = new RectOffset(9, 9, 9, 9) };
            _tabSel.normal.background = tabSel;
            _tabLabel = Label(12, Muted, FontStyle.Bold);

            _blurb = Label(11, Hint, FontStyle.Italic);
            _blurb.clipping = TextClipping.Clip;
            _blurbCentered = Label(11, Text, FontStyle.Normal);
            _blurbCentered.alignment = TextAnchor.MiddleCenter;

            _ghost = Button(ghost, ghostHover);
            _ghost.fontSize = 10;
            _ghost.fontStyle = FontStyle.Bold;
            _ghost.normal.textColor = Muted;
            _ghost.hover.textColor = Gold;
            _ghost.active.textColor = Text;

            _panel = new GUIStyle { padding = new RectOffset(2, 2, 3, 3), border = new RectOffset(10, 10, 10, 10), margin = new RectOffset(0, 0, 4, 0) };
            _panel.normal.background = panel;
            _rowBtn = Button(null, rowHover);

            _rowLabel = Label(13, Text, FontStyle.Bold);
            _rowLabel.clipping = TextClipping.Clip;
            _rowHint = Label(11, Hint, FontStyle.Normal);
            _rowHint.clipping = TextClipping.Clip;

            _keycap = Label(10, Gold, FontStyle.Bold);
            _keycap.normal.background = keycap;
            _keycap.border = new RectOffset(5, 5, 5, 5);
            _keycap.padding = new RectOffset(5, 5, 1, 2);
            _keycap.alignment = TextAnchor.MiddleCenter;

            _caption = Label(10, new Color(Gold.r, Gold.g, Gold.b, 0.85f), FontStyle.Bold);
            _caption.alignment = TextAnchor.MiddleCenter;

            _card = new GUIStyle { padding = new RectOffset(14, 10, 7, 8), border = new RectOffset(9, 9, 9, 9) };
            _card.normal.background = card;
            _cardTitle = Label(13, Text, FontStyle.Bold);
            _cardTitle.clipping = TextClipping.Clip;
            _detail = Label(12, Muted, FontStyle.Normal);
            _detail.wordWrap = true;
            _detail.margin = new RectOffset(20, 0, 1, 0);

            _tag = Label(10, Gold, FontStyle.Bold);
            _tag.normal.background = tag;
            _tag.border = new RectOffset(6, 6, 6, 6);
            _tag.padding = new RectOffset(7, 7, 2, 2);
            _tag.margin = new RectOffset(4, 0, 1, 0);
            _tag.alignment = TextAnchor.MiddleCenter;

            _footer = Label(10, Muted, FontStyle.Normal);
            _footer.alignment = TextAnchor.MiddleLeft;
            _footerHot = Label(10, Gold, FontStyle.Bold);
            _footerHot.alignment = TextAnchor.MiddleCenter;
            _footerHot.wordWrap = true;

            _iconBtn = Label(15, Gold, FontStyle.Bold);
            _iconBtn.alignment = TextAnchor.MiddleCenter;
            _iconBtn.hover.background = hover;
            _iconBtn.hover.textColor = Text;
            _iconBtn.border = new RectOffset(5, 5, 5, 5);

            _trackOn = new GUIStyle { border = new RectOffset(9, 9, 9, 9) };
            _trackOn.normal.background = trackOn;
            _trackFill = new GUIStyle { border = new RectOffset(9, 9, 9, 9) };
            _trackFill.normal.background = Rounded(18, 9f, new Color(1f, 1f, 1f, 0.45f), new Color(1f, 1f, 1f, 0.95f), 1f);
            _trackOff = new GUIStyle { border = new RectOffset(9, 9, 9, 9) };
            _trackOff.normal.background = trackOff;
            _barBg = new GUIStyle { border = new RectOffset(3, 3, 3, 3) };
            _barBg.normal.background = barBg;
            _barFill = new GUIStyle { border = new RectOffset(3, 3, 3, 3) };
            _barFill.normal.background = barFill;
        }

        private static GUIStyle Label(int size, Color colour, FontStyle style)
        {
            var s = new GUIStyle(GUI.skin.label)
            {
                fontSize = size,
                fontStyle = style,
                richText = true,
                wordWrap = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0)
            };
            s.normal.textColor = colour;
            s.hover.textColor = colour;
            return s;
        }

        /// <summary>A clickable area: transparent unless hovered (or the given background).</summary>
        private static GUIStyle Button(Texture2D bg, Texture2D hover)
        {
            var s = new GUIStyle(GUI.skin.button)
            {
                richText = true,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(6, 6, 6, 6),
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0)
            };
            s.normal.background = bg; s.hover.background = hover; s.active.background = hover ?? bg;
            s.focused.background = bg;
            s.onNormal = s.normal; s.onHover = s.hover; s.onActive = s.active; s.onFocused = s.focused;
            return s;
        }

        private Texture2D NewTexture(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            _owned.Add(t);
            return t;
        }

        private Texture2D Solid(Color c)
        {
            Texture2D t = NewTexture(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        /// <summary>Signed distance to a rounded square of the given size (negative inside).</summary>
        private static float RoundedDist(int size, float radius, int x, int y)
        {
            float half = size * 0.5f;
            float dx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - (half - radius), 0f);
            float dy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - (half - radius), 0f);
            return Mathf.Sqrt(dx * dx + dy * dy) - radius;
        }

        /// <summary>Anti-aliased rounded rectangle with an optional border, for 9-slicing.</summary>
        private Texture2D Rounded(int size, float radius, Color fill, Color border, float borderWidth)
        {
            Texture2D t = NewTexture(size, size);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = RoundedDist(size, radius, x, y);
                Color c = borderWidth > 0f ? Color.Lerp(border, fill, Mathf.Clamp01(-d - borderWidth + 0.5f)) : fill;
                c.a *= Mathf.Clamp01(0.5f - d);
                px[y * size + x] = c;
            }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>The window: a vertical gradient, a gold rim and a faint inner rim a few pixels in.</summary>
        private Texture2D Panel(int size, float radius, Color top, Color bottom, Color rim, Color inner)
        {
            Texture2D t = NewTexture(size, size);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = RoundedDist(size, radius, x, y);
                Color c = Color.Lerp(bottom, top, y / (size - 1f));          // rows run bottom-up
                float innerLine = Mathf.Clamp01(1f - Mathf.Abs(-d - 4f) * 1.4f);
                c = Color.Lerp(c, new Color(inner.r, inner.g, inner.b, c.a), inner.a * innerLine * 4f);
                c = Color.Lerp(rim, c, Mathf.Clamp01(-d - 1.2f + 0.5f));
                c.a *= Mathf.Clamp01(0.5f - d);
                px[y * size + x] = c;
            }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>A one-pixel line that fades in and out along its length.</summary>
        private Texture2D Fade()
        {
            const int n = 64;
            Texture2D t = NewTexture(n, 1);
            for (int x = 0; x < n; x++) t.SetPixel(x, 0, new Color(1f, 1f, 1f, Mathf.Sin(Mathf.PI * x / (n - 1f))));
            t.Apply();
            return t;
        }

        private Texture2D Diamond(int size)
        {
            Texture2D t = NewTexture(size, size);
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = (Mathf.Abs(x + 0.5f - half) + Mathf.Abs(y + 0.5f - half) - (half - 1f)) * 0.7071f;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d * (size / 9f))));
            }
            t.Apply();
            return t;
        }

        /// <summary>A soft elliptical glow, brightest at the top centre.</summary>
        private Texture2D Glow(int w, int h)
        {
            Texture2D t = NewTexture(w, h);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w * 2f - 1f, v = 1f - (y + 0.5f) / h;   // v = 0 at the top
                float r = Mathf.Sqrt(u * u + v * v);
                float a = Mathf.Clamp01(1f - r);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
            t.Apply();
            return t;
        }

        public void Dispose()
        {
            foreach (Texture2D t in _owned)
                if (t != null) UnityEngine.Object.Destroy(t);
            _owned.Clear();
            _icons.Dispose();
            _knob.Clear();
            _init = false;
        }
    }
}
