using System;
using Pyramid.Chaos;
using Pyramid.Player;
using Pyramid.World;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Brick Trebuchet by hand: while you stand at a loaded trebuchet with empty hands, Khepri launches a
    /// volley each time the arm is wound back (2.5 s), through the same station call as pressing E, so the
    /// server checks reach, cooldown and load. Bricks a trebuchet lays don't count as Hand-Made, so it stops
    /// before the guide's Hand-Made budget runs out (and waits when that budget is unknown, unless
    /// IgnoreHandMade is set). The trebuchet picks its own cells and may not follow an edge plan.
    /// </summary>
    internal sealed class TrebuchetBot
    {
        private const int Margin = 12;    // bricks kept in hand for the guide's 1 s lag

        private readonly BotSettings S;
        private readonly Action<string> _log;
        private long _room = -1;          // bricks machines may still lay (-1 = unknown)
        private long _spent;              // fired since the guide last counted
        private int _volleys;
        private string _lastWhy;

        public TrebuchetBot(BotSettings s, Action<string> log)
        {
            S = s;
            _log = log;
        }

        /// <summary>Called with every guide snapshot (null when the guide has nothing).</summary>
        public void SetBudget(PrestigeView pv)
        {
            long room = pv != null && pv.ready ? pv.handRoom : -1;
            if (room != _room) _spent = 0;
            _room = room;
        }

        public Line Tick(PlayerActions actor, IPlayerMode mode, bool on)
        {
            if (!on || mode != null) return null;
            Vector3 feet = actor.transform.position;
            float radius = actor.Tuning != null ? actor.Tuning.interactRadius : 2.6f;
            BrickTrebuchet tb = null, near = null;
            foreach (Station st in Station.All)
            {
                if (!(st is BrickTrebuchet b) || !b.IsSpawned) continue;
                if (b.Usable && b.InReachOf(feet, radius)) { tb = b; break; }
                if (b.InReachOf(feet, radius, 4f)) near = b;
            }
            if (tb == null)
                return near == null ? null : Line.Info("Trebuchet", near.Usable ? "step closer to launch" : "not usable here (not placed?)");

            int load = tb.DisplayBricks;
            int volley = Mathf.Min(tb.Volley, load);
            string head = $"{load}/{tb.Capacity} loaded · volley {tb.Volley}" + (_volleys > 0 ? $" · fired {_volleys}" : "");
            long left = _room < 0 ? -1 : _room - _spent;
            if (left >= 0) head += $"\nHand-Made budget: {Math.Max(0, left):N0} bricks";

            if (load <= 0) return Line.Info("Trebuchet", head + " · load it with bricks");
            if (actor.Carry.Hands != HandsKind.Empty) return Line.Info("Trebuchet", head + " · empty your hands to launch");
            if (!S.TrebuchetIgnoreHandMade)
            {
                if (left < 0) return Line.Warn("Trebuchet", head + " · waiting for the guide's Hand-Made budget");
                if (left < volley + Margin) return Line.Warn("Trebuchet", head + " · stopped: Hand-Made budget used up");
            }
            if (!tb.TryGetUseOffer(actor, out StationOffer offer))
            {
                string why = tb.UseRefusal(actor);   // the game's own reason, as its prompt would show it
                if (why != null && why != _lastWhy) _log("Trebuchet: can't launch: " + why);
                _lastWhy = why;
                return why == null || tb.Cooling ? Line.Active("Trebuchet", head + " · winding back", (float)load / tb.Capacity)
                                                 : Line.Warn("Trebuchet", head + " · " + why);
            }
            _lastWhy = null;
            if (actor.UseStation(tb, offer) == 0)
            {
                _log("Trebuchet: the game refused the launch (UseStation returned 0)");
                return Line.Warn("Trebuchet", head + " · the game refused the launch");
            }
            _spent += volley;
            _volleys++;
            _log($"Trebuchet: volley of {volley}");
            return Line.Active("Trebuchet", head + " · firing", (float)load / tb.Capacity);
        }
    }
}
