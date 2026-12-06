using System.Reflection;
using Pyramid.Build;
using Pyramid.Player;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Mason's chisel on a pyramid brick: every mallet blow lands perfect. Once the brick is loose it holds "pry" to
    /// take it out, paying the price the game shows from your own coins, only if you can afford it (and AutoPry is on).
    /// Two paces:
    ///  - normal: the game's own auto-perfect hook charges each blow to the perfect centre, as you would,
    ///  - fast ([Edge] Chisel): the blow is struck the moment the mode allows the next one, without the charge. The
    ///    server takes the blow's grade as sent and only spaces blows (0.22 s); the pry waits for its floor (0.55 s a
    ///    joint), or the server would end the session.
    /// Works the same as host or client.
    /// </summary>
    internal sealed class ChiselBot
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo FLock = typeof(ChiselMode).GetField("_lockUntil", Inst);
        private static readonly FieldInfo FCharging = typeof(ChiselMode).GetField("_charging", Inst);
        private static readonly FieldInfo FOut = typeof(ChiselMode).GetField("_outCount", Inst);
        private static readonly FieldInfo FBegin = typeof(ChiselMode).GetField("_beginTime", Inst);
        private static readonly MethodInfo MRelease = typeof(ChiselMode).GetMethod("Release", Inst, null, new[] { typeof(byte) }, null);
        private static readonly object[] Perfect = { (byte)2 };
        private static bool FastOk => FLock != null && FCharging != null && FOut != null && FBegin != null && MRelease != null;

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

            bool fast = S.EdgeChisel && FastOk;
            string kind = cm.Kind.ToString().ToLowerInvariant();
            if (!cm.Loose)
            {
                _looseSince = -1f;
                cm.TestPryHeld = false;
                cm.TestAutoPerfect = !fast;
                if (fast) StrikeNow(cm);
                float bar = cm.Joints > 0 ? Mathf.Clamp01(cm.Progress / cm.Joints) : 0f;
                string state = cm.Acked ? $"joint {Mathf.Min(cm.Joint + 1, cm.Joints)}/{cm.Joints}" : "waiting for the pyramid…";
                return Line.Active("Chiseling", $"{state} · perfect blows{(fast ? ", fast" : "")} · {kind} brick", bar);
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

            if (fast)
            {
                float wait = PryWait(cm);
                if (wait > 0f)
                {
                    cm.TestPryHeld = false;
                    return Line.Active("Chiseling", $"loose · the pyramid lets go in {wait:0.0} s · {price} coins", 1f);
                }
            }

            float now = Time.unscaledTime;
            if (_looseSince < 0f) _looseSince = now;
            // The mode wants the pry released after a resync; let go for a moment if it stalls.
            if (now < _releaseUntil) { cm.TestPryHeld = false; }
            else if (now - _looseSince > 3f) { _releaseUntil = now + 0.15f; _looseSince = now; cm.TestPryHeld = false; }
            else cm.TestPryHeld = true;
            return Line.Active("Chiseling", $"prying it out · {price} coins", 1f);
        }

        /// <summary>A perfect blow as soon as the mode's own strike pacing allows (it already spaces them for the server).</summary>
        private static void StrikeNow(ChiselMode cm)
        {
            if (!cm.Acked || (bool)FCharging.GetValue(cm) || (int)FOut.GetValue(cm) > 1) return;
            if (Time.time < (float)FLock.GetValue(cm)) return;
            MRelease.Invoke(cm, Perfect);
        }

        /// <summary>
        /// Seconds until the pry may start: the server refuses a pry before joints x 0.55 s / blow power since the
        /// session began. Its clock started before ours, so ours plus a margin is safe. The hold itself takes time too.
        /// </summary>
        private static float PryWait(ChiselMode cm)
        {
            ChiselTuning t = cm.Chisel != null ? cm.Chisel.Tuning : null;
            if (t == null) return 0f;
            float floor = cm.Joints * Mathf.Max(0f, t.minSecondsPerJoint) / Mathf.Max(0.01f, cm.BlowPower);
            float since = Time.time - (float)FBegin.GetValue(cm);
            return floor + 0.3f - Mathf.Max(0.05f, t.pryHoldSeconds) - since;
        }
    }
}
