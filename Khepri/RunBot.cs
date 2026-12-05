using System;
using System.Reflection;
using Pyramid.Data;
using Pyramid.Logistics;
using Pyramid.Player;
using Pyramid.Training;
using UnityEngine;

namespace Khepri
{
    /// <summary>Treadmill (gym) and treadwheel (Mud Wheel drum): tap fast enough to stay ahead of the belt.</summary>
    internal sealed class RunBot
    {
        internal static readonly FieldInfo FTuning =
            typeof(TrainingMode).GetField("Tuning", BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly BotSettings S;
        private readonly Action<string> _log;
        private TrainingTuning _rampTuning;
        private float _rampOriginal;

        public RunBot(BotSettings s, Action<string> log)
        {
            S = s;
            _log = log;
        }

        public Line Tick(IPlayerMode mode, bool on)
        {
            if (mode is TreadmillMode tm)
                return Drive("Treadmill", tm, tm.BeltSpeed, tm.RunnerSpeed, tm.Slip, tm.Flung,
                             r => tm.TestTapsPerSecond = r, () => tm.TestTapsPerSecond, on);
            if (mode is TreadwheelMode tw)
                return Drive("Mud Wheel", tw, tw.BeltSpeed, tw.RunnerSpeed, tw.Slip, tw.Flung,
                             r => tw.TestTapsPerSecond = r, () => tw.TestTapsPerSecond, on);
            Release();
            return null;
        }

        private Line Drive(string name, TrainingMode mode, float belt, float runner, float slip, bool flung,
                           Action<float> setRate, Func<float> getRate, bool on)
        {
            var tuning = FTuning?.GetValue(mode) as TrainingTuning;

            if (!on)
            {
                Release();
                if (getRate() != 0f) setRate(0f);
                return Line.Off(name);
            }
            if (flung)
            {
                Release();
                return Line.Warn(name, "flung off the back");
            }

            if (S.FastRamp && tuning != null) ApplyRamp(tuning);
            else Release();

            // Taps feed a smoothed cadence whose steady state equals taps/second;
            // runner speed = cadence * metresPerTap. Stay comfortably above the belt.
            float metresPerTap = tuning != null ? Mathf.Max(0.1f, tuning.metresPerTap) : 1.5f;
            float rate = belt / metresPerTap * S.TapMargin + 1f;
            setRate(rate);

            string ramp = !S.FastRamp ? "" :
                BotCore.IsHost() ? "\nfast ramp · host: full XP" : "\nfast ramp · client: server caps XP while its belt ramps";
            float beltMax = tuning != null ? Mathf.Max(0.1f, tuning.beltMaxSpeed) : 14f;
            string detail = $"belt {belt:0.0} m/s · you {runner:0.0} m/s · {rate:0.0} taps/s{ramp}";
            return slip > 0.25f
                ? Line.Warn(name, $"slipping {Mathf.Clamp01(slip) * 100f:0}% · " + detail, belt / beltMax)
                : Line.Active(name, detail, belt / beltMax);
        }

        private void ApplyRamp(TrainingTuning tuning)
        {
            if (_rampTuning != tuning)
            {
                Release();
                _rampTuning = tuning;
                _rampOriginal = tuning.beltRampSeconds;
                _log($"Fast ramp: top belt speed in {S.RampSeconds:0.##} s (was {_rampOriginal:0.##} s)");
            }
            tuning.beltRampSeconds = Mathf.Min(_rampOriginal, Mathf.Max(0.01f, S.RampSeconds));
        }

        /// <summary>Put the belt ramp back to the game's value.</summary>
        public void Release()
        {
            if (_rampTuning == null) return;
            _rampTuning.beltRampSeconds = _rampOriginal;
            _rampTuning = null;
        }
    }
}
