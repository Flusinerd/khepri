using System;
using System.Collections.Generic;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// The window's icons, drawn in code (the plugin ships no image files and the game's GUI font has no
    /// emoji). Each icon is a few anti-aliased strokes and fills on a 32 x 32 grid, rendered in the colour
    /// asked for. Textures are made on first use and kept until the window goes away.
    /// </summary>
    internal sealed class Icons : IDisposable
    {
        private const int N = 32;

        private readonly Dictionary<string, Texture2D> _cache = new Dictionary<string, Texture2D>();

        /// <summary>The icon in the given colour (null when there is no icon of that name).</summary>
        public Texture2D Get(string name, Color tint)
        {
            if (name == null || !Shapes.ContainsKey(name)) return null;
            string key = name + "#" + ColorUtility.ToHtmlStringRGBA(tint);
            if (_cache.TryGetValue(key, out Texture2D t) && t != null) return t;
            t = Render(Shapes[name], tint);
            _cache[key] = t;
            return t;
        }

        /// <summary>Which icon a chip label or card title gets (null = none).</summary>
        public static string For(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            if (label.StartsWith("Next:", StringComparison.Ordinal)) return "guide";
            switch (label)
            {
                case "All": return "all";
                case "Run": case "Treadmill": case "Mud Wheel": return "run";
                case "Weights": return "weights";
                case "Sift": case "Gold sifting": return "sift";
                case "Scrub": case "Polishing": return "scrub";
                case "Turbo": return "turbo";
                case "Pour": case "Tea pour": return "pour";
                case "Scribe": case "Scribing": return "scribe";
                case "Chisel": case "Chiseling": return "chisel";
                case "Re-enter": return "reenter";
                case "Molds": return "molds";
                case "Blow": return "blow";
                case "Pick up": return "pickup";
                case "Crucible": return "crucible";
                case "Whip": return "whip";
                case "Horn": case "Horn & cat": return "horn";
                case "Cat": return "cat";
                case "Trebuchet": return "trebuchet";
                case "Heat": return "heat";
                case "Plan place": case "Placing": return "place";
                case "Strict": return "strict";
                case "Friezes only": return "scribe";
                case "Fast ramp": return "fastramp";
                case "Fast place": return "turbo";
                case "Sift cap": return "sift";
                case "XP cap": return "weights";
                case "Fast chisel": return "chisel";
                case "Blow all": return "blow";
                case "Perfect tea": return "pour";
                case "No faint": return "heat";
                case "Fast scoop": return "molds";
                default: return null;
            }
        }

        public void Dispose()
        {
            foreach (Texture2D t in _cache.Values) if (t != null) UnityEngine.Object.Destroy(t);
            _cache.Clear();
        }

        // ------------------------------------------------------------------ drawing

        private sealed class Canvas
        {
            public readonly float[] Cov = new float[N * N];

            private void Shape(Func<float, float, float> dist)
            {
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float c = Mathf.Clamp01(0.5f - dist(x + 0.5f, y + 0.5f));
                    int i = y * N + x;
                    if (c > Cov[i]) Cov[i] = c;
                }
            }

            /// <summary>A stroke from one point to another, w wide.</summary>
            public Canvas L(float x0, float y0, float x1, float y1, float w)
            {
                Shape((x, y) => Seg(x, y, x0, y0, x1, y1) - w * 0.5f);
                return this;
            }

            /// <summary>A filled disc.</summary>
            public Canvas D(float cx, float cy, float r)
            {
                Shape((x, y) => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r);
                return this;
            }

            /// <summary>An arc of radius r from angle a0 to a1 (degrees, 0 = right, growing clockwise on screen).</summary>
            public Canvas A(float cx, float cy, float r, float a0, float a1, float w)
            {
                Shape((x, y) =>
                {
                    float ang = Mathf.Atan2(y - cy, x - cx) * Mathf.Rad2Deg;
                    if (Mathf.Repeat(ang - a0, 360f) <= a1 - a0)
                        return Mathf.Abs(Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r) - w * 0.5f;
                    float e0x = cx + r * Mathf.Cos(a0 * Mathf.Deg2Rad), e0y = cy + r * Mathf.Sin(a0 * Mathf.Deg2Rad);
                    float e1x = cx + r * Mathf.Cos(a1 * Mathf.Deg2Rad), e1y = cy + r * Mathf.Sin(a1 * Mathf.Deg2Rad);
                    float d0 = Mathf.Sqrt((x - e0x) * (x - e0x) + (y - e0y) * (y - e0y));
                    float d1 = Mathf.Sqrt((x - e1x) * (x - e1x) + (y - e1y) * (y - e1y));
                    return Mathf.Min(d0, d1) - w * 0.5f;
                });
                return this;
            }

            /// <summary>A filled rectangle with rounded corners.</summary>
            public Canvas R(float x0, float y0, float x1, float y1, float rad)
            {
                float cx = (x0 + x1) * 0.5f, cy = (y0 + y1) * 0.5f, hx = (x1 - x0) * 0.5f - rad, hy = (y1 - y0) * 0.5f - rad;
                Shape((x, y) =>
                {
                    float qx = Mathf.Abs(x - cx) - hx, qy = Mathf.Abs(y - cy) - hy;
                    float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
                    return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - rad;
                });
                return this;
            }

            /// <summary>A filled triangle.</summary>
            public Canvas T(float ax, float ay, float bx, float by, float qx, float qy)
            {
                float sign = Cross(qx, qy, ax, ay, bx, by) < 0 ? -1f : 1f;
                Shape((x, y) =>
                {
                    float d = Mathf.Min(Seg(x, y, ax, ay, bx, by), Mathf.Min(Seg(x, y, bx, by, qx, qy), Seg(x, y, qx, qy, ax, ay)));
                    bool inside = sign * Cross(x, y, ax, ay, bx, by) >= 0 && sign * Cross(x, y, bx, by, qx, qy) >= 0 && sign * Cross(x, y, qx, qy, ax, ay) >= 0;
                    return inside ? -d : d;
                });
                return this;
            }

            private static float Cross(float x, float y, float ax, float ay, float bx, float by) => (bx - ax) * (y - ay) - (by - ay) * (x - ax);

            private static float Seg(float x, float y, float ax, float ay, float bx, float by)
            {
                float dx = bx - ax, dy = by - ay;
                float t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / Mathf.Max(1e-4f, dx * dx + dy * dy));
                float px = ax + t * dx - x, py = ay + t * dy - y;
                return Mathf.Sqrt(px * px + py * py);
            }
        }

        private static Texture2D Render(Action<Canvas> draw, Color tint)
        {
            var c = new Canvas();
            draw(c);
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear
            };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                Color k = tint;
                k.a *= c.Cov[y * N + x];
                px[(N - 1 - y) * N + x] = k;   // textures run bottom-up; the shapes are drawn top-down
            }
            t.SetPixels(px);
            t.Apply(true);
            return t;
        }

        private static readonly Dictionary<string, Action<Canvas>> Shapes = new Dictionary<string, Action<Canvas>>
        {
            ["all"] = c => c.A(16, 17, 10.5f, -55, 235, 3.5f).L(16, 3.5f, 16, 15, 3.5f),
            ["run"] = c => c.D(20, 5.5f, 3.4f).L(18, 11, 14, 19, 4).L(18, 12, 24, 15, 3).L(17, 12, 10, 14, 3)
                            .L(14, 19, 20, 23, 3.5f).L(20, 23, 18, 29, 3.5f).L(14, 19, 9, 24, 3.5f).L(9, 24, 4, 24, 3.5f),
            ["weights"] = c => c.R(2, 11, 6.5f, 21, 1.5f).R(8, 7, 12.5f, 25, 1.5f).R(19.5f, 7, 24, 25, 1.5f).R(25.5f, 11, 30, 21, 1.5f).L(12, 16, 20, 16, 3.5f),
            ["sift"] = c => c.L(3, 11, 29, 11, 3).A(16, 11, 12.5f, 0, 180, 3).D(12, 16.5f, 2.2f).D(19, 17, 2.2f).D(15.5f, 21, 2.2f),
            ["scrub"] = c => c.R(3, 19, 29, 28, 2.5f).T(10, 2, 8, 9, 12, 9).T(10, 16, 8, 9, 12, 9).T(3, 9, 10, 7, 10, 11).T(17, 9, 10, 7, 10, 11)
                            .T(23, 5, 21.8f, 10, 24.2f, 10).T(23, 15, 21.8f, 10, 24.2f, 10).T(18, 10, 23, 8.8f, 23, 11.2f).T(28, 10, 23, 8.8f, 23, 11.2f),
            ["pour"] = c => c.D(15, 20, 8.5f).L(22, 19, 29.5f, 11, 3.5f).A(6, 19, 4.5f, 90, 270, 2.8f).L(10, 10, 20, 10, 3).D(15, 6.5f, 2.3f),
            ["scribe"] = c => c.L(13, 20, 24, 7, 7.5f).L(26, 4.5f, 22, 9, 3).L(4, 29, 15, 18, 2.5f),
            ["chisel"] = c => c.L(4, 28, 14, 18, 5).L(14, 18, 19, 13, 2.5f).R(17, 3, 30, 10, 2).L(23.5f, 10, 23.5f, 23, 3.2f),
            ["reenter"] = c => c.A(16, 16, 10, -90, 180, 3.2f).T(0.5f, 17, 11.5f, 17, 6, 9),
            ["molds"] = c => c.R(3, 6, 15, 14.5f, 1.5f).R(17, 6, 29, 14.5f, 1.5f).R(3, 17, 8, 25.5f, 1.5f).R(10, 17, 22, 25.5f, 1.5f).R(24, 17, 29, 25.5f, 1.5f),
            ["blow"] = c => c.L(3, 11, 20, 11, 3).A(20, 7, 4, -170, 90, 3).L(3, 18, 26, 18, 3).L(3, 25, 16, 25, 3).A(16, 29, 4, -90, 170, 3),
            ["pickup"] = c => c.R(5, 20, 27, 29, 1.5f).L(16, 17, 16, 9, 3.5f).T(16, 2, 9, 10.5f, 23, 10.5f),
            ["crucible"] = c => c.D(16, 21, 8).T(8, 20.5f, 24, 20.5f, 17, 2).T(9, 18, 15, 18, 9, 8),
            ["whip"] = c => c.L(3, 29, 10, 22, 4.5f).A(20, 22, 10, 180, 300, 2.6f).L(25, 13.3f, 29.5f, 17, 2),
            ["horn"] = c => c.L(2.5f, 16, 9, 16, 3.5f).T(6, 16, 27, 5, 27, 27).R(26, 4.5f, 30, 27.5f, 1.2f).D(4, 16, 2.6f),
            ["cat"] = c => c.D(16, 19.5f, 9.5f).T(7, 16, 8, 3, 15, 11).T(25, 16, 24, 3, 17, 11),
            ["trebuchet"] = c => c.L(3, 28.5f, 29, 28.5f, 3).L(9, 28, 16, 14, 3).L(23, 28, 16, 14, 3).L(4, 8, 27, 19, 3).R(22, 18, 30, 26, 1.5f).D(4.5f, 8, 2.8f),
            ["heat"] = c =>
            {
                c.D(16, 16, 6.5f);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * 45f * Mathf.Deg2Rad;
                    c.L(16 + 9.5f * Mathf.Cos(a), 16 + 9.5f * Mathf.Sin(a), 16 + 13.5f * Mathf.Cos(a), 16 + 13.5f * Mathf.Sin(a), 2.6f);
                }
            },
            ["place"] = c => c.T(16, 3.5f, 2.5f, 27.5f, 29.5f, 27.5f),
            ["strict"] = c => c.R(6.5f, 14, 25.5f, 28.5f, 2.5f).A(16, 14, 6.5f, 180, 360, 3.2f),
            ["turbo"] = c => c.T(19, 2, 6, 18, 16.5f, 18).T(13, 14, 26, 14, 11, 30.5f),
            ["fastramp"] = c => c.T(3, 7, 3, 25, 16, 16).T(16, 7, 16, 25, 29, 16),
            ["scarab"] = c => c.D(16, 5, 4.2f).R(12.5f, 9.8f, 19.5f, 14, 2).R(8.5f, 13, 23.5f, 29.5f, 7)
                              .L(9.5f, 16.5f, 3.5f, 12.5f, 2.2f).L(9, 21.5f, 2.5f, 21.5f, 2.2f).L(9.5f, 26, 4, 30, 2.2f)
                              .L(22.5f, 16.5f, 28.5f, 12.5f, 2.2f).L(23, 21.5f, 29.5f, 21.5f, 2.2f).L(22.5f, 26, 28, 30, 2.2f),
            ["guide"] = c => c.L(7, 4, 7, 29.5f, 2.8f).T(8, 4.5f, 27, 10.5f, 8, 17),
        };

        /// <summary>For checking the set outside the game: every icon's coverage as rows of text.</summary>
        internal static IEnumerable<KeyValuePair<string, float[]>> Preview()
        {
            foreach (var kv in Shapes)
            {
                var c = new Canvas();
                kv.Value(c);
                yield return new KeyValuePair<string, float[]>(kv.Key, c.Cov);
            }
        }
    }
}
