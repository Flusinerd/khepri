using System;
using System.Collections.Generic;
using FishNet.Object;
using Pyramid.Data;
using Pyramid.Player;
using Pyramid.World;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Blowing (or fanning, with the Hand Fan) on molds and fires for the bots, through the same
    /// ServerBlow / ServerBlowAt heartbeats the game sends while you hold RMB. Keeps the game's own
    /// limits: one target with your mouth; with the fan up to its mold count within its range. With NoLimit
    /// ([Edge] BlowAll) every target in range: the server checks only the range.
    /// Each frame the bots ask for targets (fires first, then molds); End() sends what changed.
    /// While you blow yourself, Khepri lets go so the two never fight over the same heartbeat.
    /// </summary>
    internal sealed class Blower
    {
        private const float Heartbeat = 0.4f;   // the game's blowHeartbeat (a blow lapses 1 s after the last one)

        private readonly List<Mold> _wantMolds = new List<Mold>();
        private readonly List<NetworkBehaviour> _wantFires = new List<NetworkBehaviour>();
        private readonly List<Mold> _molds = new List<Mold>();
        private readonly List<NetworkBehaviour> _fires = new List<NetworkBehaviour>();
        private PlayerActions _actor;
        private float _nextBeat;
        private bool _failed;

        public int FanLevel { get; private set; }
        public bool NoLimit { get; set; }
        public int Capacity { get; private set; }
        public int Free => Capacity - _wantMolds.Count - _wantFires.Count;
        public float MoldRange { get; private set; }
        public int Blowing => _molds.Count + _fires.Count;
        public bool Busy { get; private set; }   // the player is blowing by hand
        public bool Works => GameHooks.BlowOk && !_failed;

        /// <summary>Start of a frame: forget last frame's wishes and read the fan level.</summary>
        public void Begin(PlayerActions actor)
        {
            _wantMolds.Clear();
            _wantFires.Clear();
            if (actor != _actor) { _molds.Clear(); _fires.Clear(); _actor = actor; }
            if (actor == null) { Capacity = 0; return; }
            GameTuning t = actor.Tuning;
            FanLevel = actor.Upgrades != null ? actor.Upgrades.Level(UpgradeType.HandFan) : 0;
            Capacity = NoLimit ? 64 : FanLevel > 0 && t != null ? Mathf.Max(1, t.HandFanMaxMolds(FanLevel)) : 1;
            MoldRange = t == null ? 2.4f : FanLevel > 0 ? t.HandFanRange(FanLevel) : t.blowRange;
            Busy = actor.BlowTarget != null || actor.BlowingAt != null;
        }

        public bool WantMold(Mold m)
        {
            if (Free <= 0 || m == null || _wantMolds.Contains(m)) return false;
            _wantMolds.Add(m);
            return true;
        }

        public bool WantFire(NetworkBehaviour fire)
        {
            if (Free <= 0 || fire == null || _wantFires.Contains(fire)) return false;
            _wantFires.Add(fire);
            return true;
        }

        public bool IsBlowing(UnityEngine.Object o) => o is Mold m ? _molds.Contains(m) : o is NetworkBehaviour nb && _fires.Contains(nb);

        /// <summary>End of a frame: stop what is no longer wanted, start the new ones, keep the rest alive.</summary>
        public void End()
        {
            PlayerActions a = _actor;
            if (a == null || !Works) return;
            if (Busy) { _wantMolds.Clear(); _wantFires.Clear(); }
            try
            {
                bool added = false;
                for (int i = _molds.Count - 1; i >= 0; i--)
                    if (!_wantMolds.Contains(_molds[i])) { if (_molds[i] != null) GameHooks.Blow(a, _molds[i], false); _molds.RemoveAt(i); }
                for (int i = _fires.Count - 1; i >= 0; i--)
                    if (!_wantFires.Contains(_fires[i])) { if (_fires[i] != null) GameHooks.BlowAt(a, _fires[i], false); _fires.RemoveAt(i); }
                foreach (Mold m in _wantMolds) if (!_molds.Contains(m)) { _molds.Add(m); added = true; }
                foreach (NetworkBehaviour f in _wantFires) if (!_fires.Contains(f)) { _fires.Add(f); added = true; }

                if (Blowing == 0 || (!added && Time.time < _nextBeat)) return;
                _nextBeat = Time.time + Heartbeat;
                foreach (Mold m in _molds) GameHooks.Blow(a, m, true);
                foreach (NetworkBehaviour f in _fires) GameHooks.BlowAt(a, f, true);
            }
            catch (Exception)
            {
                _failed = true;   // the game changed under us: leave blowing to the player
                _molds.Clear();
                _fires.Clear();
            }
        }

        /// <summary>Stop every blow at once (bots off, player gone).</summary>
        public void Release()
        {
            _wantMolds.Clear();
            _wantFires.Clear();
            if (_actor != null) End();
            else { _molds.Clear(); _fires.Clear(); }
        }
    }
}
