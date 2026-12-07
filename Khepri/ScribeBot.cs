using System;
using System.Collections.Generic;
using Pyramid.Engrave;
using Pyramid.Player;
using Pyramid.World;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Scribe's Bench: traces the glyph shown on the brick (including a frieze's top and bottom
    /// register lines) with the chisel that matches each guide stroke, then presses Finish.
    /// Strokes go through the game's own DevDraw → ClientAddStroke path and the server scores them
    /// itself, so this works the same as host or client.
    /// The engraving archive allows each player a few carvings a minute (token bucket, default
    /// 6/min, burst 3). Khepri mirrors that bucket and waits instead of being refused. As host it
    /// raises the server's own limit for everyone for as long as you host (HostLimit), and its own
    /// pauses shrink to a frame or two, since strokes, Finish and the next glyph arrive at once.
    /// </summary>
    internal sealed class ScribeBot
    {
        private readonly BotSettings S;
        private readonly Action<string> _log;

        private EngraveMode _mode;
        private float _readyAt;          // short pause after entering / after each carve
        private float _finishAt = -1f;   // finish on a later frame than the strokes
        private int _traceFrame;
        private float _retryAt;
        private float _takeAt;           // next out-tray take may go out
        private int _lastQuality = -1;
        private int _carved;
        private int _seed = 1;
        private bool _traced;           // the drawing on the bench is ours

        // client-side mirror of the server's carve token bucket
        private float _tokens = -1f, _tokenTime;
        // host: raised server limit, restored on Release
        private EngraveTuning _boosted;
        private float _origRate, _origBurst;
        private const float BoostRate = 6000f, BoostBurst = 600f;

        public ScribeBot(BotSettings s, Action<string> log)
        {
            S = s;
            _log = log;
        }

        public Line Tick(PlayerActions actor, IPlayerMode mode, bool on)
        {
            if (!(mode is EngraveMode em) || em.Ended)
            {
                _mode = null;
                return null;
            }
            float now = Time.unscaledTime;
            bool fast = _boosted != null;       // host with the limit raised: everything arrives at once
            if (_mode != em)
            {
                _mode = em;
                _readyAt = now + (fast ? 0.05f : 0.6f);
                _finishAt = -1f;
                _carved = 0;
                _lastQuality = -1;
            }
            if (!on) return Line.Off("Scribing");
            EngraveTuning tun = EngravingRegistry.Active != null ? EngravingRegistry.Active.Tuning : null;
            float rate = tun != null ? Mathf.Max(0.1f, tun.createsPerMinute) : 6f;
            float burst = tun != null ? Mathf.Max(1f, tun.createBurst) : 3f;
            if (_tokens < 0f) { _tokens = burst; _tokenTime = now; }
            _tokens = Mathf.Min(burst, _tokens + (now - _tokenTime) * rate / 60f);
            _tokenTime = now;

            string pattern = em.PatternName ?? "glyph";
            string tally = _carved > 0 ? $" · {_carved} carved, last {_lastQuality}%" : "";

            // A full out-tray refuses every finish: take the carved bricks into the hands first.
            string blocked = TakeCarved(actor, em, now);
            if (blocked != null && !em.Busy) return Line.Warn("Scribing", blocked + tally);

            if (em.Busy)
            {
                _finishAt = -1f;
                return Line.Active("Scribing", $"chiselling {pattern}…{tally}", 1f);
            }

            // A finished carve resets the drawing; count it once.
            if (em.CarvedThisVisit > _carved)
            {
                _carved = em.CarvedThisVisit;
                _readyAt = now + (fast ? 0.02f : 0.5f);
                tally = $" · {_carved} carved, last {_lastQuality}%";
            }

            if (!em.CanCarve)
                return Line.Warn("Scribing", "waiting for a brick and a glyph" + tally);

            EngraveDrawing doc = em.Doc;
            if (_finishAt > 0f)
            {
                if (now < _finishAt || Time.frameCount <= _traceFrame) return Line.Active("Scribing", $"traced {pattern} · {em.Quality}%{tally}", em.Quality / 100f);
                _finishAt = -1f;
                _lastQuality = em.Quality;
                if (em.DevFinishAnyway()) _tokens = Mathf.Max(0f, _tokens - 1f);
                else _retryAt = now + 3f;
                return Line.Active("Scribing", $"finishing {pattern} · {em.Quality}%{tally}", em.Quality / 100f);
            }

            if (!doc.IsEmpty)
            {
                // Our trace was refused at Finish (out-tray full, hands full) or you drew yourself.
                string why = em.Status;
                bool limited = why != null && why.IndexOf("Too many drawings", StringComparison.OrdinalIgnoreCase) >= 0;
                if (limited && _tokens >= 1f) { _tokens = 0f; _retryAt = Mathf.Max(_retryAt, now + 60f / rate); }
                if (_traced && now >= _retryAt && _tokens >= 1f)
                {
                    _retryAt = now + 3f;
                    if (em.DevFinishAnyway()) _tokens = Mathf.Max(0f, _tokens - 1f);
                }
                if (_traced && _tokens < 1f)
                    return Line.Active("Scribing", $"server allows {rate:0} carvings a minute · next in {Mathf.CeilToInt((1f - _tokens) * 60f / rate)} s{tally}", _tokens);
                return Line.Warn("Scribing", (string.IsNullOrEmpty(why) ? (_traced ? "finishing…" : "you're carving - Khepri waits until you finish") : why) + tally);
            }
            _traced = false;

            if (now < _readyAt) return Line.Active("Scribing", $"reading {pattern}…{tally}", 0f);
            if (_tokens < 1f)
                return Line.Active("Scribing", $"server allows {rate:0} carvings a minute · next in {Mathf.CeilToInt((1f - _tokens) * 60f / rate)} s{tally}", _tokens);

            int q = Trace(em);
            _traced = q >= 0;
            if (q < 0) return Line.Warn("Scribing", "couldn't read this glyph - carve it yourself" + tally);
            _finishAt = now + (fast ? 0f : 0.25f);
            _traceFrame = Time.frameCount;
            return Line.Active("Scribing", $"traced {pattern} · {q}%{tally}", q / 100f);
        }

        /// <summary>
        /// With the out-tray full, takes its carved bricks into the hands (the server only checks the tray is in reach,
        /// so this works seated at the bench, as host or client). Returns why carving is blocked, or null.
        /// </summary>
        private string TakeCarved(PlayerActions actor, EngraveMode em, float now)
        {
            CarveTray tray = em.Bench != null ? em.Bench.OutTray : null;
            if (tray == null || tray.DisplayCount < tray.Capacity) return null;
            if (!S.ScribeTake) return "out-tray full: take the carved bricks";
            PlayerCarry c = actor != null ? actor.Carry : null;
            if (c == null || !c.CanTakeBricks || c.StackSpace <= 0) return "out-tray full and your hands can't take more: set the carved bricks down";
            if (now >= _takeAt)
            {
                _takeAt = now + 0.5f;
                if (actor.UseStation(tray, new StationOffer { Action = CarveTray.ActionTake, Payload = c.StackSpace }) != 0)
                    _retryAt = Mathf.Min(_retryAt, now + 0.3f);   // a refused finish goes again right after
            }
            return null;
        }

        /// <summary>
        /// Every frame: as host (with Scribe.HostNoLimit) the archive's carve limit stays raised for every player
        /// for as long as you host; otherwise the game's own limit is put back.
        /// </summary>
        public void HostLimit(bool host)
        {
            EngraveTuning tun = EngravingRegistry.Active != null ? EngravingRegistry.Active.Tuning : null;
            if (S.ScribeHostNoLimit && host && tun != null) Boost(tun);
            else Release();
        }

        private void Boost(EngraveTuning t)
        {
            if (t == null || _boosted == t) return;
            Release();
            _boosted = t;
            _origRate = t.createsPerMinute;
            _origBurst = t.createBurst;
            t.createsPerMinute = Mathf.Max(_origRate, BoostRate);
            t.createBurst = Mathf.Max(_origBurst, BoostBurst);
            _log($"Scribe: host carve limit raised for everyone ({_origRate:0}/min -> {t.createsPerMinute:0}/min) while you host.");
        }

        /// <summary>Restores the server's carve limit (host).</summary>
        public void Release()
        {
            if (_boosted == null) return;
            if (_boosted != null && _boosted) { _boosted.createsPerMinute = _origRate; _boosted.createBurst = _origBurst; }
            _boosted = null;
        }

        /// <summary>Draws every guide stroke with the nearest chisel width. Returns the client-side score.</summary>
        private int Trace(EngraveMode em)
        {
            EngravePatterns lib = em.Patterns;
            if (lib == null || em.PatternId == 0) return -1;
            List<EngraveStrokes.Stroke> guide = lib.PatternStrokes(em.PatternId);
            if (guide == null || guide.Count == 0) return -1;

            int userBrush = em.BrushIndex;
            float noise = Mathf.Max(0f, S.ScribeNoise);
            var rng = new System.Random(_seed++);
            var pts = new List<Vector2>(128);
            try
            {
                foreach (EngraveStrokes.Stroke st in guide)
                {
                    if (st.XY == null || st.PointCount < 1) continue;
                    em.SetBrush(NearestBrush(lib, st.Width));
                    pts.Clear();
                    float jx = 0f, jy = 0f;
                    int n = st.PointCount;
                    pts.Add(P(st, 0));
                    for (int i = 0; i + 1 < n; i++)
                    {
                        Vector2 a = P(st, i), b = P(st, i + 1);
                        int steps = Mathf.Max(1, Mathf.FloorToInt(Vector2.Distance(a, b) / 3f));
                        for (int j = 1; j <= steps; j++)
                        {
                            if (noise > 0f)
                            {
                                jx = jx * 0.8f + ((float)rng.NextDouble() * 2f - 1f) * noise * 0.6f;
                                jy = jy * 0.8f + ((float)rng.NextDouble() * 2f - 1f) * noise * 0.6f;
                            }
                            Vector2 p = Vector2.Lerp(a, b, (float)j / steps);
                            if (j < steps || i + 2 < n) p += new Vector2(jx, jy);
                            pts.Add(p);
                        }
                    }
                    if (pts.Count == 1) pts.Add(pts[0] + new Vector2(0.5f, 0f)); // a dot
                    if (em.DevDraw(pts.ToArray()) == 0) break; // face full
                }
            }
            finally
            {
                em.SetBrush(userBrush);
            }
            return em.Quality;
        }

        private static Vector2 P(EngraveStrokes.Stroke st, int i) => new Vector2(st.XY[i * 2], st.XY[i * 2 + 1]);

        private static int NearestBrush(EngravePatterns lib, byte width)
        {
            int best = 0, bestDiff = int.MaxValue;
            for (int i = 0; i < Math.Max(1, lib.BrushCount); i++)
            {
                int d = Math.Abs(lib.BrushWidth(i) - width);
                if (d < bestDiff) { bestDiff = d; best = i; }
            }
            return best;
        }
    }
}
