using Pyramid.Gold;
using Pyramid.Player;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Gold sifting: the game's own auto-perfect hook presses only within half the perfect window
    /// of a fresh peak (so it is genuinely perfect timing, not a forced result). Also empties the
    /// gold bowl into your hands when it blocks washing.
    /// </summary>
    internal sealed class SiftBot
    {
        private readonly BotSettings S;
        private float _nextTake;

        public SiftBot(BotSettings s) => S = s;

        public Line Tick(IPlayerMode mode, bool on)
        {
            if (!(mode is SiftMode sm)) return null;

            if (!on)
            {
                sm.TestAutoPerfect = false;
                return Line.Off("Gold sifting");
            }
            sm.TestAutoPerfect = true;
            if (S.EdgeSift) ClientEdge.FollowServer(sm);

            string detail = $"combo ×{sm.Combo}{(sm.Fever ? " · FEVER" : "")} · {sm.ChipsThisSession} chips this visit";
            if (sm.BowlBlocked)
            {
                if (S.SiftTakeBowl && Time.time >= _nextTake)
                {
                    bool took = sm.TestTakeBowl();
                    _nextTake = Time.time + (took ? 1f : 4f); // back off if hands are full
                    _handsFull = !took;
                }
                return Line.Warn("Gold sifting", detail + (_handsFull ? "\nbowl full · your hands are full, drop off the gold" : "\nbowl full · taking chips"));
            }
            _handsFull = false;
            return Line.Active("Gold sifting", detail, Mathf.Clamp01(sm.Swirl));
        }

        private bool _handsFull;
    }
}
