using System;
using System.Reflection;
using Pyramid.Data;
using Pyramid.Gold;
using Pyramid.Heat;
using Pyramid.Logistics;
using Pyramid.Player;
using Pyramid.Training;
using Pyramid.Treats;
using Pyramid.World;
using UnityEngine;
#if HARMONY
using HarmonyLib;
#endif

namespace Khepri
{
    /// <summary>
    /// Uses the slack the server leaves: things it checks only by a cap, not by how you got there.
    ///  - Fast place: the place interval (8 bricks a second) only exists on the client. Placing by hand, from the
    ///    trolley, and moving bricks in and out of stores repeat at [Edge] PlaceInterval instead. The server still
    ///    checks range, the cell and that you hold a brick.
    ///  - Sifting at the cap: the tray reports how much it washed, and the server accepts up to the fever rate x1.3.
    ///    Khepri reports the whole batch and the server washes as much as its budget allows.
    ///  - Training XP at the cap: treadmill, Mud Wheel, weights and sift seat report their XP, and the server accepts
    ///    up to x1.35 the station's best rate. While you train, Khepri asks for more and the server grants its cap.
    ///  - Perfect tea: the pour game is scored on the client and the server takes the number. Brews go in at 100%
    ///    without the pour game.
    ///  - No faint: the client tells the server whether you are busy, and the server only starts a faint when you
    ///    are not. Khepri always says busy.
    /// Everything goes through the game's own requests from your own player, so it works as host or client.
    /// </summary>
    internal sealed class ClientEdge
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo FKind = typeof(PlayerActions).GetField("_kind", Inst);
        private static readonly FieldInfo FStation = typeof(PlayerActions).GetField("_station", Inst);
        private static readonly FieldInfo FOffer = typeof(PlayerActions).GetField("_offer", Inst);
        private static readonly FieldInfo FNext = typeof(PlayerActions).GetField("_nextActionTime", Inst);
        private static readonly FieldInfo FLocalWashed = typeof(SiftMode).GetField("_localWashed", Inst);
        private static readonly FieldInfo FTray = typeof(SiftMode).GetField("_tray", Inst);

        /// <summary>More than any station's budget holds: the server keeps what its cap allows and drops the rest.</summary>
        private const int AskXp = 1000000;

        private static ClientEdge _inst;
        private readonly BotSettings S;
        private readonly Action<string> _log;
        private bool _patched, _failed;

        public ClientEdge(BotSettings s, Action<string> log)
        {
            S = s;
            _log = log;
            _inst = this;
        }

        public bool Failed => _failed;

        /// <summary>Hooks in the first time any part is on.</summary>
        public void Tick()
        {
            if (_patched || _failed || !S.Master) return;
            if (S.EdgePlace || S.EdgeSift || S.EdgeXp || S.EdgeTea || S.EdgeNoFaint) Patch();
        }

        /// <summary>
        /// With sifting at the cap the server washes ahead of your own pan: the client's count follows it, so the
        /// bowl and the batch on screen show what the server did.
        /// </summary>
        public static void FollowServer(SiftMode sm)
        {
            if (sm == null || FLocalWashed == null || FTray == null) return;
            if (!(FTray.GetValue(sm) is SiftingTray tray) || tray.Batch.Grams <= 0) return;
            int local = (int)FLocalWashed.GetValue(sm);
            if (tray.Washed > local) FLocalWashed.SetValue(sm, Mathf.Min(tray.Washed, tray.Batch.Grams));
        }

        // ------------------------------------------------------------------ fast place

        private void AfterAction(PlayerActions a)
        {
            if (!S.Master || !S.EdgePlace || !a.IsOwner) return;
            ActionKind kind = (ActionKind)FKind.GetValue(a);
            if (kind == ActionKind.Station)
            {
                // Brick moves only: the trolley (place, collect, load, unload) and any store's take and put.
                object st = FStation.GetValue(a);
                if (!(st is Trolley) && !(st is IBrickStore)) return;
                if (((StationOffer)FOffer.GetValue(a)).Interval <= 0f) return;
            }
            else if (kind != ActionKind.Place) return;
            float next = Time.time + Mathf.Max(0.02f, S.EdgePlaceInterval);
            if ((float)FNext.GetValue(a) > next) FNext.SetValue(a, next);
        }

        // ------------------------------------------------------------------ sifting and XP at the cap

        private void BeforeSiftReport(SiftingTray tray, ref int washedTotal)
        {
            if (!S.Master || !S.EdgeSift || !S.Sift || washedTotal <= 0) return;
            int grams = tray.Batch.Grams;
            if (grams > washedTotal) washedTotal = grams;
        }

        private void BeforeXp(PlayerStats stats, ref int amount)
        {
            if (!S.Master || !S.EdgeXp || amount <= 0 || !stats.IsOwner) return;
            amount = AskXp;
        }

        // ------------------------------------------------------------------ tea and heat

        /// <summary>True = the brew goes in at 100%.</summary>
        private bool PerfectTea => S.Master && S.EdgeTea;

        private bool NoFaint => S.Master && S.EdgeNoFaint;

        // ------------------------------------------------------------------ hooks

#if HARMONY
        private Harmony _harmony;

        private void Patch()
        {
            try
            {
                MethodInfo act = AccessTools.Method(typeof(PlayerActions), "DoAction");
                MethodInfo report = AccessTools.Method(typeof(SiftingTray), nameof(SiftingTray.ClientReport));
                MethodInfo xp = AccessTools.Method(typeof(PlayerStats), nameof(PlayerStats.SendXp));
                MethodInfo brew = AccessTools.Method(typeof(LunchHearth), nameof(LunchHearth.RequestBrew), new[] { typeof(TreatIngredient), typeof(TreatIngredient), typeof(byte) });
                MethodInfo pour = AccessTools.Method(typeof(PourPanel), nameof(PourPanel.Open));
                MethodInfo faint = AccessTools.PropertyGetter(typeof(HeatState), nameof(HeatState.OwnerCanFaint));
                if (act == null || report == null || xp == null || brew == null || pour == null || faint == null
                    || FKind == null || FStation == null || FOffer == null || FNext == null)
                    throw new MissingMethodException("the game's action, sifting, XP, tea or heat code was not found");
                _harmony = new Harmony("local.khepri.edge");
                _harmony.Patch(act, postfix: new HarmonyMethod(typeof(ClientEdge), nameof(ActionPostfix)));
                _harmony.Patch(report, prefix: new HarmonyMethod(typeof(ClientEdge), nameof(ReportPrefix)));
                _harmony.Patch(xp, prefix: new HarmonyMethod(typeof(ClientEdge), nameof(XpPrefix)));
                _harmony.Patch(brew, prefix: new HarmonyMethod(typeof(ClientEdge), nameof(BrewPrefix)));
                _harmony.Patch(pour, prefix: new HarmonyMethod(typeof(ClientEdge), nameof(PourPrefix)));
                _harmony.Patch(faint, postfix: new HarmonyMethod(typeof(ClientEdge), nameof(FaintPostfix)));
                _patched = true;
                _log("Edge ready (fast place, sifting and XP at the cap, perfect tea, no faint)");
            }
            catch (Exception e)
            {
                _failed = true;
                try { _harmony?.UnpatchSelf(); } catch { /* nothing to undo */ }
                _log("Edge off: " + e.Message);
            }
        }

        public void Dispose()
        {
            try { _harmony?.UnpatchSelf(); } catch { /* shutting down */ }
            if (ReferenceEquals(_inst, this)) _inst = null;
        }

        private static void ActionPostfix(PlayerActions __instance)
        {
            ClientEdge e = _inst;
            if (e == null || e._failed) return;
            try { e.AfterAction(__instance); }
            catch (Exception x) { e.Fail(x); }
        }

        private static void ReportPrefix(SiftingTray __instance, ref int washedTotal)
        {
            ClientEdge e = _inst;
            if (e == null || e._failed) return;
            try { e.BeforeSiftReport(__instance, ref washedTotal); }
            catch (Exception x) { e.Fail(x); }
        }

        private static void BrewPrefix(ref byte quality)
        {
            ClientEdge e = _inst;
            if (e != null && !e._failed && e.PerfectTea) quality = 100;
        }

        /// <summary>No pour game: the brew panel then asks for the brew straight away (and BrewPrefix makes it 100%).</summary>
        private static bool PourPrefix(ref bool __result)
        {
            ClientEdge e = _inst;
            if (e == null || e._failed || !e.PerfectTea) return true;
            __result = false;
            return false;
        }

        private static void FaintPostfix(ref bool __result)
        {
            ClientEdge e = _inst;
            if (e != null && !e._failed && e.NoFaint) __result = false;
        }

        private static void XpPrefix(PlayerStats __instance, ref int amount)
        {
            ClientEdge e = _inst;
            if (e == null || e._failed) return;
            try { e.BeforeXp(__instance, ref amount); }
            catch (Exception x) { e.Fail(x); }
        }
#else
        private void Patch()
        {
            _failed = true;
            _log("Edge off: built without BepInEx");
        }

        public void Dispose() { if (ReferenceEquals(_inst, this)) _inst = null; }
#endif

        /// <summary>An error in a hook must never break the game: log it once and step aside.</summary>
        private void Fail(Exception e)
        {
            if (_failed) return;
            _failed = true;
            _log("Edge switched off after an error: " + e);
        }
    }
}
