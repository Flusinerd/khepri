using System;
using System.Reflection;
using Pyramid.Logistics;
using Pyramid.Player;
using Pyramid.World;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Polishing stone: scrubs via the game's TestScrubHz (simulated mouse strokes) at a pace the
    /// stone accepts (the server rejects scrubs faster than its ScrubInterval), loads mud bricks
    /// from your hands and takes polished bricks when the output pile is full.
    /// </summary>
    internal sealed class ScrubBot
    {
        private readonly BotSettings S;
        private readonly Action<string> _log;
        private float _nextKey;

        // Turbo: the game's own client sends one brick per ScrubInterval, but the server accepts one per
        // ScrubInterval x scrubServerSlack (0.5, meant as latency slack). Turbo holds the mode's own sender
        // back and sends at the server's pace instead. A send that arrives too early is simply rejected
        // and rolled back by the game, so it degrades gracefully on a laggy client.
        private static readonly FieldInfo FLastSend = typeof(ScrubMode).GetField("_lastSend", BindingFlags.Instance | BindingFlags.NonPublic);
        private float _lastTurbo = -10f;
        private int _turboSent;
        private ScrubMode _turboMode;
        private bool _warned;

        public ScrubBot(BotSettings s, Action<string> log)
        {
            S = s;
            _log = log;
        }

        public Line Tick(PlayerActions actor, IPlayerMode mode, bool on)
        {
            if (!(mode is ScrubMode sc) || sc.Ended) return null;
            PolishingStone stone = sc.Stone;
            if (stone == null) return null;

            if (!on)
            {
                sc.TestScrubHz = 0f;
                return Line.Off("Polishing");
            }

            HandsKind hands = actor.Carry.Hands;
            string note = "";
            if (Time.time >= _nextKey)
            {
                if (S.ScrubAutoLoad && hands == HandsKind.Bricks && stone.TryGetOffer(actor, out StationOffer load))
                {
                    actor.UseStation(stone, load);
                    _nextKey = Time.time + 0.4f;
                    note = " · loading";
                }
                else if (S.ScrubAutoTake && hands == HandsKind.Empty && stone.DisplayOutput >= stone.OutputCapacity
                         && stone.TryGetSecondaryOffer(actor, out StationOffer take))
                {
                    actor.UseStation(stone, take);
                    _nextKey = Time.time + 0.4f;
                    note = " · taking polished";
                }
            }

            int input = stone.DisplayInput, output = stone.DisplayOutput, cap = stone.OutputCapacity;
            bool canWork = input > 0 && output < cap;

            // One sine cycle of TestScrubHz sweeps ~4 rub units; each brick needs WorkPerBrick units
            // and the stone takes one brick per ScrubIntervalNow.
            float interval = Mathf.Max(0.05f, stone.ScrubIntervalNow);
            bool turbo = S.ScrubTurbo && FLastSend != null;
            if (S.ScrubTurbo && FLastSend == null && !_warned)
            {
                _warned = true;
                _log("Turbo scrub unavailable (game changed ScrubMode); scrubbing at normal pace.");
            }
            float slack = stone.ScrubTuning != null ? Mathf.Clamp(stone.ScrubTuning.scrubServerSlack, 0.2f, 1f) : 0.5f;
            float pace = turbo ? Mathf.Min(1f, slack * Mathf.Max(1f, S.TurboMargin)) : 1f; // fraction of the normal interval
            float hz = canWork ? Mathf.Clamp(sc.WorkPerBrick / (4f * interval * pace) * S.ScrubSpeed, 0.5f, 8f) : 0f;
            sc.TestScrubHz = hz;

            if (_turboMode != sc) { _turboMode = sc; _turboSent = 0; _lastTurbo = -10f; }
            float progress = Mathf.Clamp01(sc.Progress01);
            if (turbo)
            {
                float now = Time.unscaledTime;
                FLastSend.SetValue(sc, now); // keep the mode's own (slower) sender closed
                float gap = interval * pace;
                if (canWork && now - _lastTurbo >= gap)
                {
                    if (actor.UseStation(stone, new StationOffer { Action = 3, Payload = 1 }) != 0)
                    {
                        _lastTurbo = now;
                        _turboSent++;
                    }
                }
                progress = Mathf.Clamp01((now - _lastTurbo) / gap);
            }

            int sent = turbo ? _turboSent : sc.Sent;
            string speed = turbo ? $"turbo x{1f / pace:0.0}" : $"scrubbing {hz:0.0} Hz";
            string counts = $"{input} mud → {output}/{cap} polished · +{sent} this visit{note}";
            if (input <= 0) return Line.Warn("Polishing", "no mud bricks on the stone\n" + counts);
            if (output >= cap)
                return Line.Warn("Polishing", (hands == HandsKind.Empty ? "polished pile full" : "polished pile full · empty your hands") + "\n" + counts);
            return Line.Active("Polishing", speed + " · " + counts, progress);
        }
    }
}
