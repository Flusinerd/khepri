using System.Reflection;
using Pyramid.Data;
using Pyramid.Treats;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Tea pour at the lunch hearth: holds each pour (via the panel's TestHoldA/B overrides, i.e. the
    /// same as holding LMB/RMB) until the predicted final amount - including what still flows after
    /// release - reaches its share of the fill line, then presses Done. The quality is the game's
    /// own score of that pour; the bot never reports a made-up value.
    /// </summary>
    internal sealed class PourBot
    {
        private static readonly FieldInfo FTuning =
            typeof(PourGame).GetField("_t", BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly BotSettings S;
        private PourPanel _panel;
        private float _nextFind;
        private bool _controlling;
        private bool _doneSent;

        public PourBot(BotSettings s) => S = s;

        public Line Tick(bool on)
        {
            if (_panel == null && Time.unscaledTime >= _nextFind)
            {
                _nextFind = Time.unscaledTime + 2f;
                _panel = Object.FindAnyObjectByType<PourPanel>(FindObjectsInactive.Include);
            }
            if (_panel == null || !_panel.IsOpen)
            {
                _controlling = false;
                _doneSent = false;
                return null;
            }

            PourGame g = _panel.Game;
            if (!on)
            {
                if (_controlling) PourPanel.TestHoldA = PourPanel.TestHoldB = null;
                _controlling = false;
                return Line.Off("Tea pour");
            }
            _controlling = true;

            if (g.Done)
            {
                PourPanel.TestHoldA = PourPanel.TestHoldB = false;
                return Line.Info("Tea pour", $"done · score {g.Score * 100f:0}%", g.Score);
            }

            var t = FTuning?.GetValue(g) as TreatTuning;
            float flowMax = t != null ? Mathf.Max(0.01f, t.pourFlowMax) : 0.42f;
            float fall = t != null ? Mathf.Max(0.1f, t.pourFallPerSecond) : 2.2f;
            float dt = Mathf.Max(0.001f, Time.unscaledDeltaTime);

            float targetA = g.TargetRatio * g.FillLine;
            float targetB = (1f - g.TargetRatio) * g.FillLine;

            // After release, flow decays linearly at `fall`/s: remaining pour = flowMax * f^2 / (2*fall).
            // Plus two frames of lag between our decision and the panel reading it.
            bool holdA = g.AmountA + Coast(g.FlowA, flowMax, fall, dt) < targetA;
            bool holdB = g.AmountB + Coast(g.FlowB, flowMax, fall, dt) < targetB;
            PourPanel.TestHoldA = holdA;
            PourPanel.TestHoldB = holdB;

            if (!holdA && !holdB && !g.Flowing && g.Volume > 0.05f && !_doneSent)
            {
                _doneSent = true;
                _panel.DevDone();
            }

            return Line.Active("Tea pour",
                $"colour {g.ColourScore * 100f:0}% · fill {g.FillScore * 100f:0}%\n" +
                $"ratio {g.Ratio:0.00} → {g.TargetRatio:0.00} · volume {g.Volume:0.00} → {g.FillLine:0.00}",
                Mathf.Clamp01(g.Volume / Mathf.Max(0.01f, g.FillLine)));
        }

        private static float Coast(float flow, float flowMax, float fall, float dt) =>
            flowMax * flow * flow / (2f * fall) + flowMax * flow * dt * 2f;
    }
}
