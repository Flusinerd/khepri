using System;
using System.Collections.Generic;
using Pyramid.Fun;
using Pyramid.Player;
using Pyramid.Workers;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Overseer Whip metronome: while the whip is in your hand, Khepri cracks it at each Shabti crew in
    /// reach just as its +50% boost runs out, never often enough to start the protest
    /// (the crew downs tools after 5 cracks in 14 s; one crack per boost is at most 3 in that window,
    /// and Khepri also counts its own cracks to stay under). Uses the whip's own Crack call
    /// (local effect plus CmdCrack), so the server checks reach and cooldown; works as host or client.
    /// </summary>
    internal sealed class WhipBot
    {
        private readonly BotSettings S;
        private readonly Action<string> _log;
        private readonly Dictionary<ShabtiSeats, List<float>> _mine = new Dictionary<ShabtiSeats, List<float>>();
        private bool _failed;
        private string _last = "";
        private float _lastUntil;

        public WhipBot(BotSettings s, Action<string> log)
        {
            S = s;
            _log = log;
        }

        public Line Tick(PlayerActions actor, IPlayerMode mode, bool on)
        {
            PlayerWhip w = PlayerWhip.Local;
            if (!on || mode != null || w == null || !w.IsOut) return null;
            if (_failed || !GameHooks.WhipOk) return Line.Warn("Whip", "this game version hides the crack call; metronome off");
            WhipTuning t = w.Tuning;
            ShabtiRoster roster = ShabtiRoster.Active;
            if (t == null || roster == null) return null;

            Vector3 chest = w.Logic.Chest(actor.transform) + Vector3.up * 0.4f;
            float now = Time.time;
            int crews = 0, boosted = 0, protesting = 0;
            ShabtiSeats pick = null;
            ushort pickId = 0;
            Vector3 pickAt = default;
            float pickLeft = float.MaxValue;
            foreach (ShabtiSeats s in ShabtiSeats.AllSeats)
            {
                if (s == null || !s.IsSpawned || s.CrewCount <= 0) continue;
                if (!InReach(s, roster, chest, t.reach, out ushort id, out Vector3 at)) continue;
                crews++;
                if (s.Protesting) { protesting++; continue; }
                if (s.Striking) continue;
                float left = s.WhipLeft01 * t.boostSeconds;
                if (s.Whipped) boosted++;
                if (left > S.WhipLead) continue;
                if (Recent(s, now, t.protestWindow) >= Mathf.Max(1, t.protestAfter - 2)) continue;
                if (left < pickLeft) { pickLeft = left; pick = s; pickId = id; pickAt = at; }
            }
            if (crews == 0) return Line.Info("Whip", "no crew within the whip's reach");

            if (pick != null && !actor.Carry.ToolSwitchPending && GameHooks.CanCrack(w))
            {
                try
                {
                    GameHooks.Crack(w, 2, pickId, pickAt);
                    if (!_mine.TryGetValue(pick, out List<float> l)) _mine[pick] = l = new List<float>();
                    l.Add(now);
                    _last = "cracked at " + pick.DisplayName;
                    _lastUntil = now + 1.5f;
                }
                catch (Exception e)
                {
                    _failed = true;
                    _log("Whip: metronome stopped after an error: " + e);
                    return Line.Warn("Whip", "stopped after an error (see the log)");
                }
            }

            string d = $"{boosted}/{crews} crews boosted" + (protesting > 0 ? $" · {protesting} protesting" : "");
            if (now < _lastUntil) d += " · " + _last;
            return protesting > 0 ? Line.Warn("Whip", d) : Line.Active("Whip", d, crews > 0 ? (float)boosted / crews : -1f);
        }

        /// <summary>The server's reach rule for a crack at a crew: the nearer of the Shabti and the edge of its seats.</summary>
        private static bool InReach(ShabtiSeats s, ShabtiRoster roster, Vector3 chest, float reach, out ushort id, out Vector3 at)
        {
            id = 0;
            at = default;
            foreach (ShabtiRecord r in s.Crew)
            {
                if (r.Id == 0 || (r.Place != ShabtiPlaceKind.Seated && r.Place != ShabtiPlaceKind.Post)) continue;
                Vector3 p = roster.WorldPointOf(in r);
                float d = Mathf.Min(Vector3.Distance(chest, p), Vector3.Distance(chest, s.transform.position) - s.Reach);
                if (d > reach) continue;
                id = r.Id;
                at = p;
                return true;
            }
            return false;
        }

        private int Recent(ShabtiSeats s, float now, float window)
        {
            if (!_mine.TryGetValue(s, out List<float> l)) return 0;
            l.RemoveAll(x => now - x > window);
            return l.Count;
        }
    }
}
