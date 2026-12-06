using System;
using Pyramid.Data;
using Pyramid.Player;
using Pyramid.World;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// The clay and mold loop, where you stand (it never moves you):
    /// at a clay pit with the pot out it scoops at the pace the server accepts until the pot is full;
    /// near molds it pours into every mold that is filling, collects ready bricks while your stack has room,
    /// and blows (or fans, with the Hand Fan) on the molds that are drying.
    /// Each step is the game's own DoScoop / DoPour / DoCollect / blow heartbeat, aimed at the mold in reach,
    /// so the server checks range, phase and rate as usual. Works the same as host or client.
    /// </summary>
    internal sealed class MoldBot
    {
        private readonly BotSettings S;
        private readonly Action<string> _log;
        private readonly Blower _blow;
        private PlayerActions _hooked;
        private bool _mine;              // our own call is running (its Performed event is not the player's)
        private float _playerActedUntil; // the player is doing it by hand: step aside
        private float _nextAct;
        private float _scoopReady;
        private bool _failed;
        private bool _wasBlowing;
        private readonly System.Collections.Generic.List<Mold> _dry = new System.Collections.Generic.List<Mold>();

        public MoldBot(BotSettings s, Action<string> log, Blower blow)
        {
            S = s;
            _log = log;
            _blow = blow;
        }

        public Line Tick(PlayerActions actor, IPlayerMode mode, bool on)
        {
            Hook(actor);
            if (!on || mode != null) return null;
            if (_failed || !GameHooks.MoldOk) return Line.Warn("Molds", "this game version hides the clay actions; mold helper off");

            PlayerCarry carry = actor.Carry;
            GameTuning t = actor.Tuning;
            if (carry == null || t == null) return null;
            Vector3 feet = actor.transform.position;
            float reach = t.interactRadius;

            // what is around us
            int filling = 0, drying = 0, ready = 0;
            Mold pourTo = null, collectFrom = null, blown = null;
            _dry.Clear();
            float pourD = float.MaxValue, collectD = float.MaxValue;
            foreach (Mold m in Mold.All)
            {
                if (m == null || !m.IsSpawned || GameHooks.MoldHeld(m)) continue;
                float d = GameHooks.MoldFlat(m, feet);
                if (d > Mathf.Max(reach, _blow.MoldRange) + 2f) continue;
                bool inReach = GameHooks.MoldInReach(m, feet, reach);
                MoldPhase ph = m.DisplayPhase;
                if (ph == MoldPhase.Drying)
                {
                    if (d <= _blow.MoldRange) { drying++; _dry.Add(m); }
                }
                else if (ph == MoldPhase.Filling && m.DisplayNeeded > 0 && inReach)
                {
                    filling++;
                    if (d < pourD) { pourD = d; pourTo = m; }
                }
                if (m.IsReady && inReach)
                {
                    ready += m.ReadyBricks;
                    if (d < collectD) { collectD = d; collectFrom = m; }
                }
            }
            // blow on the molds closest to ready first: their bricks come out soonest
            if (S.MoldBlow && _dry.Count > 0)
            {
                _dry.Sort((a, b) => b.DryProgress.CompareTo(a.DryProgress));
                foreach (Mold m in _dry)
                    if (_blow.WantMold(m) && blown == null) blown = m;
            }
            ClayPit pit = carry.PotOut && carry.ClaySpace > 0 ? ClayPit.ScoopReachOf(feet) : null;
            if (pit == null && filling == 0 && drying == 0 && ready == 0) return null;

            string what = Summary(carry, filling, drying, ready);
            if (Time.time < _playerActedUntil) return Line.Info("Molds", what + " · you're on it");
            if (carry.HeldRef != 0) return Line.Info("Molds", what + " · hands full");

            try
            {
                // collect first (frees the mold for the next pour), then pour, then scoop
                if (collectFrom != null && carry.CanTakeBricks && carry.StackSpace > 0 && S.MoldCollect)
                {
                    if (Time.time >= _nextAct) { Run(() => GameHooks.Collect(actor, collectFrom)); _nextAct = Time.time + t.repeatActionInterval; }
                    return Line.Active("Molds", what + " · collecting");
                }
                if (pourTo != null && carry.PotOut && carry.Clay > 0 && S.MoldPour)
                {
                    if (Time.time >= _nextAct) { Run(() => GameHooks.Pour(actor, pourTo)); _nextAct = Time.time + t.repeatActionInterval; }
                    return Line.Active("Molds", what + " · pouring");
                }
                if (pit != null && carry.CanTakeClay && S.MoldScoop && (carry.Hands == HandsKind.Empty || carry.Hands == HandsKind.Clay))
                {
                    if (Time.time >= _scoopReady)
                    {
                        Run(() => GameHooks.Scoop(actor, pit));
                        // the server refills one scoop per ScoopInterval x slack; keep a margin over it
                        _scoopReady = Time.time + carry.ScoopInterval * Mathf.Max(GameHooks.ScoopSlack(actor) * (S.EdgeScoop ? Mathf.Min(S.MoldScoopMargin, 1.03f) : S.MoldScoopMargin), 0.5f);
                    }
                    return Line.Active("Molds", what + " · scooping", carry.ClayCapacity > 0 ? (float)carry.Clay / carry.ClayCapacity : -1f);
                }
            }
            catch (Exception e)
            {
                _failed = true;
                _log("Molds: helper stopped after an error: " + e);
                return Line.Warn("Molds", "stopped after an error (see the log)");
            }

            if (drying > 0 && _blow.Busy) return Line.Info("Molds", what + " · you're blowing");
            if (drying > 0 && S.MoldBlow && _blow.Works)
            {
                if (blown == null) return Line.Info("Molds", what + " · blowing taken (crucible first)");
                bool sent = _blow.IsBlowing(blown);
                if (sent && !_wasBlowing) _log($"Molds: {(_blow.FanLevel > 0 ? "fanning" : "blowing on")} {drying} drying mold(s), {GameHooks.MoldFlat(blown, feet):0.0} m away");
                _wasBlowing = sent;
                string verb = _blow.FanLevel > 0 ? $"fanning {_blow.Blowing}" : _blow.Blowing > 1 ? $"blowing on {_blow.Blowing}" : "blowing";
                return Line.Active("Molds", what + $" · {verb} · dries {blown.Data.Rate * 100f:0.0}%/s", blown.DryProgress);
            }
            _wasBlowing = false;
            return Line.Info("Molds", what);
        }

        private static string Summary(PlayerCarry c, int filling, int drying, int ready)
        {
            string s = $"pot {c.Clay}/{c.ClayCapacity} g";
            if (filling > 0) s += $" · {filling} filling";
            if (drying > 0) s += $" · {drying} drying";
            if (ready > 0) s += $" · {ready} ready";
            return s;
        }

        private void Run(Action a)
        {
            _mine = true;
            try { a(); }
            finally { _mine = false; }
        }

        /// <summary>Notice when the player scoops, pours or collects by hand, so the two of us don't double up.</summary>
        private void Hook(PlayerActions actor)
        {
            if (actor == _hooked) return;
            if (_hooked != null) _hooked.Performed -= OnPerformed;
            _hooked = actor;
            if (actor != null) actor.Performed += OnPerformed;
        }

        private void OnPerformed(ActionKind k)
        {
            if (_mine) return;
            if (k == ActionKind.Scoop || k == ActionKind.Pour || k == ActionKind.Collect) _playerActedUntil = Time.time + 0.6f;
        }

        public void Dispose() => Hook(null);
    }
}
