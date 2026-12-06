using System;
using Pyramid.Fun;
using Pyramid.Player;
using Pyramid.World;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Pharaoh's Horn and Bastet, when you stand by them: sounds the horn as soon as the Pharaoh has
    /// recovered (45 s of favour: molds dry faster, players move faster), and pets Bastet whenever her
    /// purr runs out (30 s per pet), never three times in six seconds, which would make her hiss and
    /// ignore you. Uses the horn's own E tap (OnUseTap) and the station call behind clicking Bastet
    /// (UseStation), so the server checks reach and cooldowns; works as host or client.
    /// </summary>
    internal sealed class HornCatBot
    {
        private const float PetGap = 7f;   // Bastet hisses at 3 pets within 6 s; one per 7 s can never get there

        private readonly BotSettings S;
        private readonly Action<string> _log;
        private PharaohsHorn[] _horns = Array.Empty<PharaohsHorn>();
        private float _nextScan;
        private float _nextHorn;
        private float _nextPet;
        private string _last = "";
        private float _lastUntil;

        public HornCatBot(BotSettings s, Action<string> log)
        {
            S = s;
            _log = log;
        }

        public Line Tick(PlayerActions actor, IPlayerMode mode, bool hornOn, bool catOn)
        {
            if ((!hornOn && !catOn) || mode != null) return null;
            Vector3 feet = actor.transform.position;
            float radius = actor.Tuning != null ? actor.Tuning.interactRadius : 2.6f;
            string hornState = null, catState = null;
            bool acted = false;

            if (hornOn) hornState = Horn(actor, feet, radius, ref acted);
            if (catOn) catState = Cat(actor, feet, radius, ref acted);
            if (hornState == null && catState == null) return null;

            string d = hornState != null && catState != null ? hornState + "\n" + catState : hornState ?? catState;
            if (Time.time < _lastUntil) d += " · " + _last;
            return acted || Time.time < _lastUntil ? Line.Active("Horn & cat", d) : Line.Info("Horn & cat", d);
        }

        private string Horn(PlayerActions actor, Vector3 feet, float radius, ref bool acted)
        {
            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + 2f;
                _horns = UnityEngine.Object.FindObjectsByType<PharaohsHorn>(FindObjectsInactive.Exclude);
            }
            foreach (PharaohsHorn h in _horns)
            {
                if (h == null || !h.IsSpawned || !h.Usable) continue;
                bool tapNear = GameHooks.Flat(h.UseTapPoint - feet) <= h.UseTapReach;
                bool stationNear = h.InReachOf(feet, radius);
                if (!tapNear && !stationNear) continue;

                TeamBuffs buffs = TeamBuffs();
                float cd = buffs != null ? buffs.HornCooldownLeft : -1f;
                if (cd > 0f) return $"Horn: recovers in {PharaohsHorn.Clock(cd)}";
                if (Time.unscaledTime < _nextHorn) return "Horn: sounding…";
                if (tapNear && h.UseTapAvailable(actor, out _))
                {
                    h.OnUseTap(actor);
                    Did("horn sounded");
                }
                else if (stationNear && h.TryGetOffer(actor, out StationOffer offer) && actor.UseStation(h, offer) != 0)
                {
                    Did("horn sounded");
                }
                else return "Horn: ready, can't sound it from here";
                _nextHorn = Time.unscaledTime + 3f;
                acted = true;
                return "Horn: sounded";
            }
            return null;
        }

        private string Cat(PlayerActions actor, Vector3 feet, float radius, ref bool acted)
        {
            foreach (Station st in Station.All)
            {
                if (!(st is BastetCat cat) || !cat.IsSpawned || !cat.Usable || !cat.InReachOf(feet, radius)) continue;
                float left = cat.PurrSecondsLeft;
                if (left > S.CatLead) return $"Bastet: purring {PharaohsHorn.Clock(left)}";
                if (Time.unscaledTime < _nextPet) return "Bastet: waiting so she won't hiss";
                if (!cat.TryGetOffer(actor, out StationOffer offer)) return "Bastet: ignoring you (or your hands are full)";
                if (actor.UseStation(cat, offer) == 0) return "Bastet: can't pet her right now";
                _nextPet = Time.unscaledTime + PetGap;
                Did("petted Bastet");
                acted = true;
                return "Bastet: petted";
            }
            return null;
        }

        private static TeamBuffs _buffs;
        private static TeamBuffs TeamBuffs()
        {
            if (_buffs == null) _buffs = UnityEngine.Object.FindAnyObjectByType<TeamBuffs>();
            return _buffs;
        }

        private void Did(string what)
        {
            _last = what;
            _lastUntil = Time.time + 2f;
            _log("Horn & cat: " + what);
        }
    }
}
