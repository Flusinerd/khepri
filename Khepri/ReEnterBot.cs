using System;
using System.Reflection;
using Pyramid.Player;
using Pyramid.Training;
using Pyramid.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Khepri
{
    /// <summary>
    /// If you get taken off a training station without leaving on purpose (idle kick, fling, lost
    /// focus), step back on - as long as you're still within reach. Goes through
    /// PlayerActions.UseStation, the same path as pressing E.
    /// Leaving yourself (E / Space / Q / Esc) is respected.
    /// </summary>
    internal sealed class ReEnterBot
    {
        private static readonly FieldInfo FStation =
            typeof(TrainingMode).GetField("Station", BindingFlags.Instance | BindingFlags.NonPublic);

        private const float Reach = 2.5f;
        private const int MaxTries = 3;

        private readonly BotSettings S;
        private readonly Action<string> _log;
        private TrainingStation _last;
        private float _leftAt = -1f;
        private float _lastLeaveKey = -10f;
        private float _next;
        private int _tries;

        public ReEnterBot(BotSettings s, Action<string> log)
        {
            S = s;
            _log = log;
        }

        public Line Tick(PlayerActions actor, IPlayerMode mode, bool on)
        {
            TrackLeaveKeys(actor);
            float now = Time.unscaledTime;

            if (mode is TrainingMode tm)
            {
                _last = FStation?.GetValue(tm) as TrainingStation;
                _leftAt = -1f;
                _tries = 0;
                return null;
            }
            if (mode != null) { _last = null; return null; } // resting, scrubbing, ... : not ours
            if (_last == null) return null;

            if (_leftAt < 0f)
            {
                _leftAt = now;
                if (now - _lastLeaveKey < 0.6f) { _last = null; return null; } // you left on purpose
            }
            if (!on || _tries >= MaxTries || _last == null || !_last.Usable
                || !_last.InReachOf(actor.transform.position, Reach))
            {
                _last = null;
                return null;
            }
            string where = _last.WorkplaceName;
            if (!actor.Input.Active) return Line.Info("Re-enter", $"{where} · waiting for game input (window focus / UI mode)");
            if (now - _leftAt < 1f || now < _next) return Line.Info("Re-enter", $"stepping back onto {where}…");

            _tries++;
            _next = now + 1.5f;
            if (_last.TryGetUseOffer(actor, out StationOffer offer) && actor.UseStation(_last, offer) != 0)
                _log($"Re-entered {where}");
            return Line.Info("Re-enter", $"stepping back onto {where}…");
        }

        private void TrackLeaveKeys(PlayerActions actor)
        {
            PlayerInputReader input = actor.Input;
            bool pressed = input != null && (input.UsePressed || input.JumpPressed || input.DropPressed);
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) pressed = true;
            if (pressed) _lastLeaveKey = Time.unscaledTime;
        }
    }
}
