using System;
using Pyramid.Heat;
using Pyramid.Player;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Shows your heat and, when you are off a station and getting hot, drinks from a water jar
    /// or lies down on a reed lounger that is within the game's normal reach.
    /// Uses the same OnUseTap calls as pressing E, so the server applies its usual checks.
    /// (You can't faint while on a station, so it stays out of the way there.)
    /// </summary>
    internal sealed class HeatBot
    {
        private readonly BotSettings S;
        private readonly Action<string> _log;
        private WaterJar[] _jars = Array.Empty<WaterJar>();
        private ReedLounger[] _beds = Array.Empty<ReedLounger>();
        private float _nextScan;
        private float _nextAct;
        private string _lastAction = "";
        private float _lastActionUntil;

        public HeatBot(BotSettings s, Action<string> log)
        {
            S = s;
            _log = log;
        }

        public Line Tick(PlayerActions actor, IPlayerMode mode, bool on)
        {
            HeatState h = HeatState.Local;
            if (h == null) return null;

            float heat = h.Heat;
            HeatPhase phase = h.Phase;
            float bar = Mathf.Clamp01(heat / 100f);
            string head = $"{heat:0} / 100" + (phase != HeatPhase.Normal ? $" · {phase}" : "");

            if (heat < 40f && phase == HeatPhase.Normal && Time.time >= _lastActionUntil) return null;   // cool: nothing to show
            if (!on) return Line.Info("Heat", head + " · auto-cooling off", bar);
            if (Time.time < _lastActionUntil) return Line.Info("Heat", head + " · " + _lastAction, bar);
            if (mode != null)
                return heat >= S.DrinkAt ? Line.Info("Heat", head + " · can't faint while busy", bar) : Line.Info("Heat", head, bar);
            if (phase == HeatPhase.Fainted || heat < S.DrinkAt || Time.time < _nextAct)
                return heat >= S.DrinkAt ? Line.Warn("Heat", head, bar) : Line.Info("Heat", head, bar);

            Scan();
            HeatTuning t = h.Tuning;
            Vector3 feet = actor.transform.position;

            WaterJar jar = NearestJar(feet, t != null ? t.jarReach : 2.2f);
            if (jar != null)
            {
                jar.OnUseTap(actor);
                _nextAct = Time.time + 1.5f;
                Did($"drinking (heat {heat:0})");
                return Line.Info("Heat", head + " · drinking", bar);
            }

            if (heat >= S.RestAt)
            {
                ReedLounger bed = NearestBed(feet, t != null ? t.loungerReach : 2.4f);
                if (bed != null)
                {
                    bed.OnUseTap(actor);
                    _nextAct = Time.time + 3f;
                    Did($"lying down (heat {heat:0})");
                    return Line.Info("Heat", head + " · lying down", bar);
                }
                return Line.Warn("Heat", head + "\nHOT · get to shade, water or a lounger", bar);
            }
            return Line.Warn("Heat", head + " · warm, no water jar in reach", bar);
        }

        private void Did(string what)
        {
            _lastAction = what;
            _lastActionUntil = Time.time + 2.5f;
            _log("Heat: " + what);
        }

        private void Scan()
        {
            if (Time.time < _nextScan) return;
            _nextScan = Time.time + 2f;
            _jars = UnityEngine.Object.FindObjectsByType<WaterJar>(FindObjectsInactive.Exclude);
            _beds = UnityEngine.Object.FindObjectsByType<ReedLounger>(FindObjectsInactive.Exclude);
        }

        private WaterJar NearestJar(Vector3 feet, float reach)
        {
            WaterJar best = null;
            float bestD = reach;
            foreach (WaterJar j in _jars)
            {
                if (j == null || !j.Usable || j.Sips <= 0) continue;
                float d = Flat(j.UsePoint - feet);
                if (d <= bestD) { bestD = d; best = j; }
            }
            return best;
        }

        private ReedLounger NearestBed(Vector3 feet, float reach)
        {
            ReedLounger best = null;
            float bestD = reach;
            foreach (ReedLounger b in _beds)
            {
                if (b == null || !b.Usable || b.Occupied) continue;
                float d = Flat(b.UsePoint - feet);
                if (d <= bestD) { bestD = d; best = b; }
            }
            return best;
        }

        private static float Flat(Vector3 v)
        {
            v.y = 0f;
            return v.magnitude;
        }
    }
}
