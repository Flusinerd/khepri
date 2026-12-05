using System;
using System.Reflection;
using Pyramid.Data;
using Pyramid.Player;
using Pyramid.Training;
using UnityEngine;

namespace Khepri
{
    /// <summary>Weight bench: press while the needle is inside the perfect zone.</summary>
    internal sealed class WeightsBot
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo FNeedle = typeof(WeightsMode).GetField("_needle", Inst);
        private static readonly FieldInfo FDir = typeof(WeightsMode).GetField("_dir", Inst);
        private static readonly FieldInfo FSpot = typeof(WeightsMode).GetField("_spot", Inst);
        private static readonly FieldInfo FLockUntil = typeof(WeightsMode).GetField("_lockUntil", Inst);

        private readonly BotSettings S;
        private readonly bool _reflectionOk;

        public WeightsBot(BotSettings s, Action<string> log)
        {
            S = s;
            _reflectionOk = RunBot.FTuning != null && FNeedle != null && FDir != null && FSpot != null && FLockUntil != null;
            if (!_reflectionOk)
                log("Weights: game fields not found (game update?) - using snap mode.");
        }

        public Line Tick(IPlayerMode mode, bool on)
        {
            if (!(mode is WeightsMode wm)) return null;

            if (!on)
            {
                wm.TestAutoPerfect = false;
                return Line.Off("Weights");
            }
            if (S.WeightsSnap || !_reflectionOk)
            {
                wm.TestAutoPerfect = true;
                return Line.Active("Weights", $"snap mode · {wm.Reps} reps · combo ×{wm.Combo}");
            }
            wm.TestAutoPerfect = false;

            var tuning = (TrainingTuning)RunBot.FTuning.GetValue(wm);
            float needle = (float)FNeedle.GetValue(wm);
            float dir = (float)FDir.GetValue(wm);
            float spot = (float)FSpot.GetValue(wm);
            float lockUntil = (float)FLockUntil.GetValue(wm);
            int combo = wm.Combo;

            Line status = Line.Active("Weights", $"{wm.Reps} reps · combo ×{combo} · needle {needle:0.00} → spot {spot:0.00}", needle);
            if (Time.time < lockUntil) return status;

            float half = tuning.SweetSpotWidth(combo) * 0.5f;
            float perfectHalf = half * tuning.perfectFraction;
            float goodHalf = half * tuning.goodFraction;
            float step = tuning.NeedleSpeed(combo) * Time.deltaTime;

            float d0 = needle - spot;     // distance now
            float d1 = d0 + dir * step;   // predicted distance next frame
            bool inPerfect = Mathf.Abs(d0) <= perfectHalf * S.PerfectAim;
            // Needle too fast to land inside the perfect zone: press on the frame closest to the centre.
            bool bestCrossingFrame = Mathf.Sign(d0) != Mathf.Sign(d1)
                                     && Mathf.Abs(d0) <= Mathf.Abs(d1)
                                     && Mathf.Abs(d0) <= goodHalf;

            if (inPerfect || bestCrossingFrame) wm.TestPress(dead: false);
            return status;
        }
    }
}
