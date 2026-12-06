using System;
using System.Collections.Generic;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// The Khepri overlay: a draggable IMGUI window in a night-sandstone / gold theme.
    /// All textures are generated at runtime (rounded, anti-aliased, 9-sliced).
    /// </summary>
    internal sealed class KhepriUi
    {
        private const int WindowId = 0x4B485052; // "KHPR"
        private const float Width = 384f;

        // ---- palette ----
        private static readonly Color Gold = new Color32(0xE6, 0xBE, 0x63, 0xFF);
        private static readonly Color GoldDim = new Color32(0x8F, 0x71, 0x37, 0xFF);
        private static readonly Color Night = new Color32(0x15, 0x11, 0x0C, 0xF0);
        private static readonly Color Text = new Color32(0xF4, 0xE8, 0xCB, 0xFF);
        private static readonly Color Muted = new Color32(0xB1, 0x9F, 0x7E, 0xFF);
        private static readonly Color Green = new Color32(0x7C, 0xD9, 0x8E, 0xFF);
        private static readonly Color Amber = new Color32(0xF2, 0xA7, 0x3C, 0xFF);
        private static readonly Color Red = new Color32(0xF0, 0x6A, 0x5A, 0xFF);
        private static readonly Color Nile = new Color32(0x7E, 0xB8, 0xE6, 0xFF);
        private static readonly Color Stone = new Color32(0x7B, 0x70, 0x5F, 0xFF);

        public Rect Rect = new Rect(24, 24, Width, 100);

        private BotSettings _s;
        private List<Line> _lines;
        private Line _guide;
        private bool _host, _uiMode, _interactive;
        private Action<string> _log;

        private bool _init;
        private GUIStyle _window, _title, _tag, _tagWarn, _subtitle, _chipOn, _chipOff, _card, _cardTitle,
                         _detail, _section, _footer, _footerHot, _iconBtn, _barBg, _barFill;
        private Texture2D _white, _circle;
        private readonly List<Texture2D> _owned = new List<Texture2D>();
        private readonly Icons _icons = new Icons();

        public void Draw(BotSettings s, List<Line> lines, Line guide, bool host, bool uiMode, bool interactive, Action<string> log)
        {
            _s = s; _lines = lines; _guide = guide; _host = host; _uiMode = uiMode; _interactive = interactive; _log = log;
            Init();

            float scale = Mathf.Clamp(s.UiScale * Screen.height / 1080f, 0.6f, 3f);
            Matrix4x4 saved = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            Rect.width = Width;
            Rect = GUILayout.Window(WindowId, Rect, DrawWindow, GUIContent.none, _window, GUILayout.Width(Width));

            float sw = Screen.width / scale, sh = Screen.height / scale;
            Rect.x = Mathf.Clamp(Rect.x, 0f, Mathf.Max(0f, sw - Rect.width));
            Rect.y = Mathf.Clamp(Rect.y, 0f, Mathf.Max(0f, sh - 48f));

            GUI.matrix = saved;
        }

        // ------------------------------------------------------------------ window body

        private void DrawWindow(int id)
        {
            // Header
            GUILayout.BeginHorizontal();
            GUILayout.Label("K H E P R I", _title);
            GUILayout.Label(_host ? "HOST" : "CLIENT", _tag);
            if (!_s.Master) GUILayout.Label("PAUSED", _tagWarn);
            GUILayout.FlexibleSpace();
            Chip(("All", Key(_s.MasterKey), () => _s.Master, v => _s.Master = v), 64f, 22f);
            GUILayout.Space(6);
            if (Clickable(_s.Collapsed ? "+" : "–", _iconBtn, GUILayout.Width(24), GUILayout.Height(22)))
                _s.Collapsed = !_s.Collapsed;
            GUILayout.EndHorizontal();
            GUILayout.Label("the scarab keeps the work rolling", _subtitle);
            Divider();

            if (!_s.Collapsed)
            {
                Section("Stations");
                ChipGrid(
                    ("Run", Key(_s.RunningKey), () => _s.Running, v => _s.Running = v),
                    ("Weights", Key(_s.WeightsKey), () => _s.Weights, v => _s.Weights = v),
                    ("Sift", Key(_s.SiftKey), () => _s.Sift, v => _s.Sift = v),
                    ("Scrub", Key(_s.ScrubKey), () => _s.Scrub, v => _s.Scrub = v),
                    ("Pour", Key(_s.PourKey), () => _s.Pour, v => _s.Pour = v),
                    ("Scribe", Key(_s.ScribeKey), () => _s.Scribe, v => _s.Scribe = v),
                    ("Chisel", Key(_s.ChiselKey), () => _s.Chisel, v => _s.Chisel = v),
                    ("Re-enter", null, () => _s.ReEnter, v => _s.ReEnter = v));
                Section("Around you");
                ChipGrid(
                    ("Molds", null, () => _s.Mold, v => _s.Mold = v),
                    ("Blow", null, () => _s.MoldBlow, v => _s.MoldBlow = v),
                    ("Pick up", null, () => _s.MoldCollect, v => _s.MoldCollect = v),
                    ("Crucible", null, () => _s.Crucible, v => _s.Crucible = v),
                    ("Whip", null, () => _s.Whip, v => _s.Whip = v),
                    ("Horn", null, () => _s.Horn, v => _s.Horn = v),
                    ("Cat", null, () => _s.Cat, v => _s.Cat = v),
                    ("Trebuchet", null, () => _s.Trebuchet, v => _s.Trebuchet = v),
                    ("Heat", null, () => _s.Heat, v => _s.Heat = v));
                Section("Building & tweaks");
                ChipGrid(
                    ("Plan place", Key(_s.PlaceKey), () => _s.Place, v => _s.Place = v),
                    ("Strict", null, () => _s.PlaceStrictInside, v => _s.PlaceStrictInside = v),
                    ("Friezes only", null, () => _s.PlaceFriezeOnly, v => _s.PlaceFriezeOnly = v),
                    ("Turbo", null, () => _s.ScrubTurbo, v => _s.ScrubTurbo = v),
                    ("Fast ramp", null, () => _s.FastRamp, v => _s.FastRamp = v));
                Section("Server's slack");
                ChipGrid(
                    ("Fast place", null, () => _s.EdgePlace, v => _s.EdgePlace = v),
                    ("Sift cap", null, () => _s.EdgeSift, v => _s.EdgeSift = v),
                    ("XP cap", null, () => _s.EdgeXp, v => _s.EdgeXp = v),
                    ("Fast chisel", null, () => _s.EdgeChisel, v => _s.EdgeChisel = v),
                    ("Blow all", null, () => _s.EdgeBlow, v => _s.EdgeBlow = v),
                    ("Perfect tea", null, () => _s.EdgeTea, v => _s.EdgeTea = v),
                    ("No faint", null, () => _s.EdgeNoFaint, v => _s.EdgeNoFaint = v),
                    ("Fast scoop", null, () => _s.EdgeScoop, v => _s.EdgeScoop = v));
                GUILayout.Space(10);
            }

            foreach (Line line in _lines) Card(line);
            if (_guide != null) Card(_guide);   // the guide's next step, from the same snapshot the dashboard shows

            // Footer
            GUILayout.Space(2);
            if (_uiMode)
                GUILayout.Label($"UI mode · drag the title · click the chips · [{_s.UiKey}] back to the game", _footerHot);
            else
                GUILayout.Label($"[{_s.UiKey}] move & click   ·   [{_s.MasterKey}] pause all   ·   [{_s.OverlayKey}] hide", _footer);
            if (!string.IsNullOrEmpty(_s.PlannerUrl))
                GUILayout.Label($"Planner  ·  {_s.PlannerUrl}  ·  {Planner.TitleOf(_s.PlannerGoal)}", _footerHot);

            if (_interactive) GUI.DragWindow(new Rect(0, 0, 10000, 46));
        }

        private const int Columns = 4;
        private const float ChipGap = 4f;

        /// <summary>A small gold caption over a group of chips.</summary>
        private void Section(string title)
        {
            GUILayout.Space(6);
            GUILayout.Label(title.ToUpperInvariant(), _section);
            GUILayout.Space(3);
        }

        /// <summary>Chips in fixed columns: a short last row keeps the same chip width instead of stretching.</summary>
        private void ChipGrid(params (string label, string key, Func<bool> get, Action<bool> set)[] chips)
        {
            float w = (Width - _window.padding.horizontal - ChipGap * (Columns - 1)) / Columns;
            for (int i = 0; i < chips.Length; i += Columns)
            {
                if (i > 0) GUILayout.Space(ChipGap);
                GUILayout.BeginHorizontal();
                for (int j = i; j < Math.Min(i + Columns, chips.Length); j++)
                {
                    if (j > i) GUILayout.Space(ChipGap);
                    Chip(chips[j], w, 24f);
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }
        }

        private void Chip((string label, string key, Func<bool> get, Action<bool> set) c, float w, float h)
        {
            bool on = c.get();
            string text = c.key == null ? c.label : $"{c.label} <size=10><color=#{(on ? "B9DDBF" : Hex(Muted))}>{c.key}</color></size>";
            var content = new GUIContent(" " + text, _icons.Get(Icons.For(c.label), on ? Text : Muted));
            if (Clickable(content, on ? _chipOn : _chipOff, GUILayout.Width(w), GUILayout.Height(h)))
            {
                c.set(!on);
                _log($"{c.label} {(!on ? "ON" : "OFF")} (overlay)");
            }
        }

        private void Card(Line line)
        {
            Color tone = ToneColor(line.Tone);
            GUILayout.BeginVertical(_card);

            GUILayout.BeginHorizontal();
            Texture2D icon = _icons.Get(Icons.For(line.Title), tone);
            Rect dot = GUILayoutUtility.GetRect(18, 18, GUILayout.Width(18), GUILayout.Height(18));
            if (Event.current.type == EventType.Repaint)
            {
                if (icon != null) GUI.DrawTexture(new Rect(dot.x, dot.y + 1, 15, 15), icon);
                else
                {
                    Color old = GUI.color;
                    GUI.color = tone;
                    GUI.DrawTexture(new Rect(dot.x + 3, dot.y + 5, 8, 8), _circle);
                    GUI.color = old;
                }
            }
            GUILayout.Label(line.Title, _cardTitle, GUILayout.MaxWidth(Width - 150f));
            GUILayout.FlexibleSpace();
            GUILayout.Label($"<color=#{Hex(tone)}>{line.Tag ?? ToneWord(line.Tone)}</color>", _tag);
            GUILayout.EndHorizontal();

            if (!_s.Collapsed && !string.IsNullOrEmpty(line.Detail))
                GUILayout.Label(line.Detail, _detail);

            if (line.Bar >= 0f)
            {
                GUILayout.Space(3);
                Rect r = GUILayoutUtility.GetRect(10, 6, GUILayout.ExpandWidth(true), GUILayout.Height(6));
                if (Event.current.type == EventType.Repaint)
                {
                    _barBg.Draw(r, false, false, false, false);
                    float f = Mathf.Clamp01(line.Bar);
                    if (f > 0.01f)
                    {
                        Color old = GUI.color;
                        GUI.color = line.Title == "Heat" ? HeatColor(f) : tone;
                        _barFill.Draw(new Rect(r.x, r.y, Mathf.Max(6f, r.width * f), r.height), false, false, false, false);
                        GUI.color = old;
                    }
                }
            }

            GUILayout.EndVertical();
            GUILayout.Space(5);
        }

        private void Divider()
        {
            GUILayout.Space(4);
            Rect r = GUILayoutUtility.GetRect(10, 1, GUILayout.ExpandWidth(true), GUILayout.Height(1));
            if (Event.current.type == EventType.Repaint)
            {
                Color old = GUI.color;
                GUI.color = new Color(GoldDim.r, GoldDim.g, GoldDim.b, 0.6f);
                GUI.DrawTexture(r, _white);
                GUI.color = new Color(Gold.r, Gold.g, Gold.b, 0.9f);
                GUI.DrawTexture(new Rect(r.x, r.y, 42, 1), _white); // gold accent at the left
                GUI.color = old;
            }
            GUILayout.Space(8);
        }

        /// <summary>A button when the mouse is free; a plain label otherwise (so a locked cursor can't click it).</summary>
        private bool Clickable(string text, GUIStyle style, params GUILayoutOption[] opts) => Clickable(new GUIContent(text), style, opts);

        private bool Clickable(GUIContent content, GUIStyle style, params GUILayoutOption[] opts)
        {
            if (_interactive) return GUILayout.Button(content, style, opts);
            GUILayout.Label(content, style, opts);
            return false;
        }

        // ------------------------------------------------------------------ helpers

        private static string Key(UnityEngine.InputSystem.Key k) =>
            k == UnityEngine.InputSystem.Key.None ? null : k.ToString();

        private static Color ToneColor(Tone t) =>
            t == Tone.Active ? Green : t == Tone.Warn ? Amber : t == Tone.Info ? Nile : Stone;

        private static string ToneWord(Tone t) =>
            t == Tone.Active ? "ACTIVE" : t == Tone.Warn ? "CHECK" : t == Tone.Info ? "INFO" : "PAUSED";

        private static Color HeatColor(float f) =>
            f < 0.6f ? Color.Lerp(Green, Amber, f / 0.6f) : Color.Lerp(Amber, Red, (f - 0.6f) / 0.4f);

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        // ------------------------------------------------------------------ styles

        private void Init()
        {
            if (_init) return;
            _init = true;

            _white = Solid(Color.white);
            _circle = Rounded(16, 8f, Color.white, Color.white, 0f);

            Texture2D win = Rounded(40, 12f, Night, new Color(Gold.r, Gold.g, Gold.b, 0.85f), 1.2f);
            Texture2D chipOn = Rounded(24, 7f, new Color32(0x2A, 0x4A, 0x2E, 0xFF), new Color(Green.r, Green.g, Green.b, 0.75f), 1f);
            Texture2D chipOnHover = Rounded(24, 7f, new Color32(0x33, 0x5C, 0x38, 0xFF), Green, 1f);
            Texture2D chipOff = Rounded(24, 7f, new Color32(0x26, 0x20, 0x18, 0xFF), new Color(Stone.r, Stone.g, Stone.b, 0.7f), 1f);
            Texture2D chipOffHover = Rounded(24, 7f, new Color32(0x30, 0x29, 0x1F, 0xFF), Stone, 1f);
            Texture2D card = Rounded(24, 8f, new Color(1f, 0.93f, 0.78f, 0.045f), new Color(Gold.r, Gold.g, Gold.b, 0.14f), 1f);
            Texture2D tag = Rounded(16, 6f, new Color(Gold.r, Gold.g, Gold.b, 0.12f), new Color(Gold.r, Gold.g, Gold.b, 0.35f), 1f);
            Texture2D tagWarn = Rounded(16, 6f, new Color(Amber.r, Amber.g, Amber.b, 0.18f), new Color(Amber.r, Amber.g, Amber.b, 0.6f), 1f);
            Texture2D barBg = Rounded(8, 3f, new Color(1f, 1f, 1f, 0.08f), new Color(1f, 1f, 1f, 0.08f), 0f);
            Texture2D barFill = Rounded(8, 3f, Color.white, Color.white, 0f);
            Texture2D hover = Rounded(16, 5f, new Color(Gold.r, Gold.g, Gold.b, 0.15f), new Color(0, 0, 0, 0), 0f);

            _window = new GUIStyle
            {
                padding = new RectOffset(14, 14, 10, 10),
                border = new RectOffset(14, 14, 14, 14)
            };
            _window.normal.background = win;
            _window.onNormal.background = win; // focused window uses onNormal

            _title = Label(18, Gold, FontStyle.Bold);
            _title.margin = new RectOffset(0, 6, 2, 0);

            _tag = Label(10, Gold, FontStyle.Bold);
            _tag.normal.background = tag;
            _tag.border = new RectOffset(6, 6, 6, 6);
            _tag.padding = new RectOffset(7, 7, 2, 2);
            _tag.margin = new RectOffset(4, 0, 6, 0);
            _tag.alignment = TextAnchor.MiddleCenter;

            _tagWarn = new GUIStyle(_tag);
            _tagWarn.normal.background = tagWarn;
            _tagWarn.normal.textColor = Amber;

            _subtitle = Label(10, Muted, FontStyle.Italic);
            _subtitle.margin = new RectOffset(1, 0, 0, 0);

            _chipOn = Chip(chipOn, chipOnHover, Text);
            _chipOff = Chip(chipOff, chipOffHover, Muted);

            _card = new GUIStyle
            {
                padding = new RectOffset(10, 10, 6, 8),
                border = new RectOffset(9, 9, 9, 9)
            };
            _card.normal.background = card;

            _cardTitle = Label(13, Text, FontStyle.Bold);
            _cardTitle.clipping = TextClipping.Clip;
            _section = Label(10, new Color(Gold.r, Gold.g, Gold.b, 0.75f), FontStyle.Bold);
            _section.margin = new RectOffset(1, 0, 0, 0);
            _detail = Label(12, Muted, FontStyle.Normal);
            _detail.wordWrap = true;
            _detail.margin = new RectOffset(16, 0, 0, 0);

            _footer = Label(10, Muted, FontStyle.Normal);
            _footer.alignment = TextAnchor.MiddleCenter;
            _footer.wordWrap = true;
            _footerHot = new GUIStyle(_footer);
            _footerHot.normal.textColor = Gold;
            _footerHot.fontStyle = FontStyle.Bold;

            _iconBtn = Label(15, Gold, FontStyle.Bold);
            _iconBtn.alignment = TextAnchor.MiddleCenter;
            _iconBtn.hover.background = hover;
            _iconBtn.hover.textColor = Text;
            _iconBtn.border = new RectOffset(5, 5, 5, 5);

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

        private static GUIStyle Chip(Texture2D bg, Texture2D hover, Color text)
        {
            var s = new GUIStyle(GUI.skin.button)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                richText = true,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(8, 8, 8, 8),
                padding = new RectOffset(4, 4, 5, 5),   // the icon scales to the height left inside: about 14 px
                margin = new RectOffset(0, 0, 0, 0),
                imagePosition = ImagePosition.ImageLeft
            };
            s.normal.background = bg; s.normal.textColor = text;
            s.hover.background = hover; s.hover.textColor = Text;
            s.active.background = hover; s.active.textColor = Gold;
            s.focused.background = bg; s.focused.textColor = text;
            s.onNormal = s.normal; s.onHover = s.hover; s.onActive = s.active; s.onFocused = s.focused;
            return s;
        }

        private Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            _owned.Add(t);
            return t;
        }

        /// <summary>Anti-aliased rounded rectangle with an optional border, for 9-slicing.</summary>
        private Texture2D Rounded(int size, float radius, Color fill, Color border, float borderWidth)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - (half - radius), 0f);
                float dy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - (half - radius), 0f);
                float d = Mathf.Sqrt(dx * dx + dy * dy) - radius;         // < 0 inside
                float coverage = Mathf.Clamp01(0.5f - d);
                Color c = borderWidth > 0f ? Color.Lerp(border, fill, Mathf.Clamp01(-d - borderWidth + 0.5f)) : fill;
                c.a *= coverage;
                px[y * size + x] = c;
            }
            t.SetPixels(px);
            t.Apply();
            _owned.Add(t);
            return t;
        }

        public void Dispose()
        {
            foreach (Texture2D t in _owned)
                if (t != null) UnityEngine.Object.Destroy(t);
            _owned.Clear();
            _icons.Dispose();
            _init = false;
        }
    }
}
