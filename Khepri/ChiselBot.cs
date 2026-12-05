using Pyramid.Build;
using Pyramid.Player;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Mason's chisel on a pyramid brick: the game's own auto-perfect hook charges each mallet blow to
    /// the perfect centre and keeps the mode's strike pacing (the server rejects blows that come too fast).
    /// Once the brick is loose it holds "pry" to take it out, paying the price the game shows from your
    /// own coins, only if you can afford it (and AutoPry is on). Works the same as host or client.
    /// </summary>
    internal sealed class ChiselBot
    {
        private readonly BotSettings S;
        private ChiselMode _mode;
        private float _looseSince = -1f;
        private float _releaseUntil;

        public ChiselBot(BotSettings s) => S = s;

        public Line Tick(PlayerActions actor, IPlayerMode mode, bool on)
        {
            if (!(mode is ChiselMode cm) || cm.Ended)
            {
                _mode = null;
                return null;
            }
            if (_mode != cm) { _mode = cm; _looseSince = -1f; }

            if (!on)
            {
                cm.TestAutoPerfect = false;
                cm.TestPryHeld = false;
                return Line.Off("Chiseling");
            }

            string kind = cm.Kind.ToString().ToLowerInvariant();
            if (!cm.Loose)
            {
                _looseSince = -1f;
                cm.TestPryHeld = false;
                cm.TestAutoPerfect = true;
                float bar = cm.Joints > 0 ? Mathf.Clamp01(cm.Progress / cm.Joints) : 0f;
                string state = cm.Acked ? $"joint {Mathf.Min(cm.Joint + 1, cm.Joints)}/{cm.Joints}" : "waiting for the pyramid…";
                return Line.Active("Chiseling", $"{state} · perfect blows · {kind} brick", bar);
            }

            // Loose: pry it out (costs coins from your purse).
            cm.TestAutoPerfect = false;
            long price = cm.Chisel != null ? cm.Chisel.PriceFor(cm.Cell) : 0;
            long coins = actor.Carry != null ? actor.Carry.Coins : 0;
            if (!S.ChiselAutoPry)
            {
                cm.TestPryHeld = false;
                return Line.Info("Chiseling", $"loose · hold pry to take it out ({price} coins)");
            }
            if (coins < price)
            {
                cm.TestPryHeld = false;
                return Line.Warn("Chiseling", $"loose · prying costs {price} coins, you carry {coins}");
            }

            float now = Time.unscaledTime;
            if (_looseSince < 0f) _looseSince = now;
            // The mode wants the pry released after a resync; let go for a moment if it stalls.
            if (now < _releaseUntil) { cm.TestPryHeld = false; }
            else if (now - _looseSince > 3f) { _releaseUntil = now + 0.15f; _looseSince = now; cm.TestPryHeld = false; }
            else cm.TestPryHeld = true;
            return Line.Active("Chiseling", $"prying it out · {price} coins", 1f);
        }
    }
}
