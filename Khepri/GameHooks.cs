using System;
using System.Reflection;
using Pyramid.Fun;
using Pyramid.Player;
using Pyramid.World;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Private members of the game that the world helpers call. Each one is the same method the
    /// game runs when you press the key yourself (it predicts locally and sends the usual server RPC),
    /// so the server applies its normal range, phase and rate checks, as host or as client.
    /// A member that can't be found leaves the feature that needs it switched off.
    /// </summary>
    internal static class GameHooks
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Type PA = typeof(PlayerActions);

        private static readonly FieldInfo FMold = PA.GetField("_mold", Inst);
        private static readonly FieldInfo FPit = PA.GetField("_pit", Inst);
        private static readonly MethodInfo MScoop = PA.GetMethod("DoScoop", Inst, null, Type.EmptyTypes, null);
        private static readonly MethodInfo MPour = PA.GetMethod("DoPour", Inst, null, Type.EmptyTypes, null);
        private static readonly MethodInfo MCollect = PA.GetMethod("DoCollect", Inst, null, Type.EmptyTypes, null);
        private static readonly MethodInfo MBlow = PA.GetMethod("ServerBlow", Inst, null, new[] { typeof(Mold), typeof(bool) }, null);
        private static readonly MethodInfo MBlowAt = PA.GetMethod("ServerBlowAt", Inst, null, new[] { typeof(FishNet.Object.NetworkBehaviour), typeof(bool) }, null);
        private static readonly FieldInfo FScoopSlack = PA.GetField("scoopServerSlack", Inst);

        private static readonly Type PW = typeof(PlayerWhip);
        private static readonly MethodInfo MCrack = PW.GetMethod("Crack", Inst, null, new[] { typeof(byte), typeof(int), typeof(Vector3) }, null);
        private static readonly PropertyInfo PCanCrack = PW.GetProperty("CanCrackNow", Inst);

        public static bool MoldOk => FMold != null && FPit != null && MScoop != null && MPour != null && MCollect != null;
        public static bool BlowOk => MBlow != null && MBlowAt != null;
        public static bool WhipOk => MCrack != null && PCanCrack != null;

        /// <summary>The server's scoop allowance: one scoop per ScoopInterval × this (game default 0.8).</summary>
        public static float ScoopSlack(PlayerActions a)
        {
            try { return FScoopSlack != null ? Mathf.Clamp((float)FScoopSlack.GetValue(a), 0.1f, 1f) : 1f; }
            catch { return 1f; }
        }

        public static void Scoop(PlayerActions a, ClayPit pit) => WithTargets(a, null, pit, MScoop);
        public static void Pour(PlayerActions a, Mold m) => WithTargets(a, m, null, MPour);
        public static void Collect(PlayerActions a, Mold m) => WithTargets(a, m, null, MCollect);

        /// <summary>Point the action at our target for one call, then give the aim back what it had.</summary>
        private static void WithTargets(PlayerActions a, Mold mold, ClayPit pit, MethodInfo m)
        {
            object oldMold = FMold.GetValue(a), oldPit = FPit.GetValue(a);
            try
            {
                if (mold != null) FMold.SetValue(a, mold);
                if (pit != null) FPit.SetValue(a, pit);
                m.Invoke(a, null);
            }
            finally
            {
                FMold.SetValue(a, oldMold);
                FPit.SetValue(a, oldPit);
            }
        }

        public static void Blow(PlayerActions a, Mold m, bool on) => MBlow.Invoke(a, new object[] { m, on });
        public static void BlowAt(PlayerActions a, FishNet.Object.NetworkBehaviour t, bool on) => MBlowAt.Invoke(a, new object[] { t, on });

        public static bool CanCrack(PlayerWhip w)
        {
            try { return (bool)PCanCrack.GetValue(w); }
            catch { return false; }
        }

        public static void Crack(PlayerWhip w, byte kind, int payload, Vector3 point) =>
            MCrack.Invoke(w, new object[] { kind, payload, point });

        /// <summary>Same reach test the server uses for pouring and collecting (without its latency slack).</summary>
        public static bool MoldInReach(Mold m, Vector3 feet, float radius)
        {
            if (m.Placeable != null) return m.Placeable.InReachOf(feet, radius);
            return Flat(m.transform.position - feet) <= radius;
        }

        public static float MoldFlat(Mold m, Vector3 feet)
        {
            if (m.Placeable != null) return m.Placeable.FlatDistanceTo(feet);
            return Flat(m.transform.position - feet);
        }

        public static bool MoldHeld(Mold m) => m.Placeable != null && m.Placeable.IsHeld;

        public static float Flat(Vector3 v)
        {
            v.y = 0f;
            return v.magnitude;
        }
    }
}
