using Pyramid.Data;
using Pyramid.Gold;
using Pyramid.Player;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Goldsmith's Crucible bellows by mouth: while you stand within blowing range of a crucible that has
    /// chips to melt or bricks to gild, Khepri blows into its fire to hold it white-hot
    /// (white-hot gilds with a quarter fewer gold chips). It steps aside when Pot Bellows already blow on
    /// that crucible. Uses the game's own blow heartbeat (ServerBlowAt), so it works as host or client.
    /// </summary>
    internal sealed class CrucibleBot
    {
        private readonly BotSettings S;
        private readonly Blower _blow;
        private GoldCrucible _heating;   // hysteresis: keep blowing this one up to the top of the band

        public CrucibleBot(BotSettings s, Blower blow)
        {
            S = s;
            _blow = blow;
        }

        public Line Tick(PlayerActions actor, IPlayerMode mode, bool on)
        {
            if (!on || mode != null) { _heating = null; return null; }
            Vector3 feet = actor.transform.position;
            GameTuning pt = actor.Tuning;
            float range = _blow.MoldRange;

            GoldCrucible c = null;
            float best = float.MaxValue;
            foreach (GoldCrucible g in GoldCrucible.Crucibles)
            {
                if (g == null || !g.IsSpawned || !g.BlowWanted) continue;
                float d = GameHooks.Flat(g.BlowPoint - feet) - Mathf.Max(0f, g.BlowRadius);
                if (d <= range && d < best) { best = d; c = g; }
            }
            if (c == null) { _heating = null; return null; }

            GoldTuning t = c.Tuning;
            float white = t != null ? t.whiteHotHeat : 0.85f;
            float heat = c.Heat;
            string head = $"heat {heat * 100f:0}% · white-hot from {white * 100f:0}%";
            bool work = c.DisplayInput > 0 || c.DisplayChips > 0;
            if (!work) { _heating = null; return Line.Info("Crucible", head + " · nothing to melt or gild"); }
            if (BellowsOn(c)) { _heating = null; return Line.Info("Crucible", head + " · Pot Bellows blow on it"); }
            if (_blow.Busy) return Line.Info("Crucible", head + " · you're blowing");
            if (!_blow.Works) return Line.Warn("Crucible", "this game version hides the blow call; bellows off");

            float low = Mathf.Min(0.99f, white + S.CrucibleMargin), high = Mathf.Min(1f, low + 0.05f);
            if (heat < low) _heating = c;
            else if (heat >= high) _heating = null;
            if (_heating == c && _blow.WantFire(c))
                return Line.Active("Crucible", head + " · blowing", Mathf.Clamp01(heat));
            return heat >= white ? Line.Info("Crucible", head + " · WHITE-HOT", Mathf.Clamp01(heat)) : Line.Warn("Crucible", head, Mathf.Clamp01(heat));
        }

        private static bool BellowsOn(GoldCrucible c)
        {
            foreach (PotBellows b in PotBellows.Bellows)
                if (b != null && b.Running && b.InCone(c.BlowPoint)) return true;
            return false;
        }
    }
}
