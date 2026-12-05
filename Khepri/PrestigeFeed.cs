using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Pyramid.Build;
using Pyramid.Ending;
using Pyramid.Player;
using Pyramid.World;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Copies the pyramid (every cell's brick kind, the carvings on it) off the replicated state on the main
    /// thread, then lets <see cref="PrestigeLab"/> score it and its what-if plans on a worker thread.
    /// Host: the server's own clock and "who built it" counts. Client: the same numbers through the game's
    /// Architect's Table request if one stands in the world, otherwise the time tier is an estimate.
    /// </summary>
    internal sealed class PrestigeFeed
    {
        private const float MinGap = 6f, MaxGap = 20f;

        private Task<PrestigeView> _job;
        private PrestigeView _last;
        private float _nextRun, _lastRun = -999f;
        private int _lastPlaced = -1;
        private string _lastGoal, _lastPin;
        private float _nextError;

        // per-minute tally of what was placed, by kind
        private sealed class Bucket { public float start; public long[] placed = new long[4]; public long carved; }
        private readonly List<Bucket> _buckets = new List<Bucket>();
        private long[] _kindTotals;
        private long _carvedTotal = -1;
        private readonly double[] _savedRate = new double[4];

        // client: the Architect's Table answer
        private float _nextAsk;
        private int _tableSeen;
        private double _tableActive = -1, _tableActiveAt;
        private long[] _tableShares;       // permille per source, from the "who built it" goals

        /// <summary>Where the measured bricks-per-minute are kept between sessions (null = nowhere).</summary>
        public string RatesPath
        {
            get => _ratesPath;
            set { _ratesPath = value; LoadRates(); }
        }
        private string _ratesPath;
        private float _nextSave;
        private string _savedText;

        public void Reset()
        {
            _last = null; _job = null; _lastPlaced = -1; _buckets.Clear(); _kindTotals = null; _carvedTotal = -1;
            _tableActive = -1; _tableShares = null; _tableSeen = ArchitectsTable.Received;
        }

        public PrestigeView Tick(PyramidState pyr, Snapshot s, string goal, string pin, Action<string> log)
        {
            float now = Time.unscaledTime;
            if (_lastPlaced >= 0 && s.placed < _lastPlaced - 5) Reset();     // a new world, or a prestige
            if (_job != null && _job.IsCompleted)
            {
                if (_job.Status == TaskStatus.RanToCompletion) _last = _job.Result;
                else if (now > _nextError)
                {
                    _nextError = now + 60f;
                    log("Prestige what-if failed: " + (_job.Exception?.GetBaseException().Message ?? "cancelled"));
                }
                _job = null;
            }
            if (!s.host) AskTable(now);

            bool asked = goal != _lastGoal || pin != _lastPin;     // switched on the dashboard: answer at once, not after the usual gap
            bool changed = s.placed != _lastPlaced || asked;
            bool due = _job == null && (asked || now >= _nextRun && (changed ? now - _lastRun >= MinGap : now - _lastRun >= MaxGap));
            if (due || _last == null && _job == null)
            {
                try
                {
                    LabInput q = Capture(pyr, s, goal, now);
                    q.pin = pin;
                    _lastPlaced = s.placed;
                    _lastGoal = goal;
                    _lastPin = pin;
                    _lastRun = now;
                    _nextRun = now + MinGap;
                    _job = Task.Run(() => PrestigeLab.Run(q));
                }
                catch (Exception e)
                {
                    _nextRun = now + 30f;
                    _lastGoal = goal;                               // do not retry every tick because of the switch
                    _lastPin = pin;
                    if (now > _nextError) { _nextError = now + 60f; log("Prestige capture failed: " + e); }
                }
            }
            return _last ?? new PrestigeView { ready = false, why = "Scoring the pyramid…" };
        }

        // ---------------------------------------------------------------- main thread: copy the state

        private LabInput Capture(PyramidState pyr, Snapshot s, string goal, float now)
        {
            PyramidLayout layout = pyr.Layout;
            PyramidProgress prog = pyr.Progress;
            int n = layout.Layers.Count;
            var q = new LabInput { half = new int[n], cells = new byte[n][], goal = goal };
            for (int l = 0; l < n; l++)
            {
                q.half[l] = layout.LayerHalfExtent(l);
                int side = 2 * q.half[l] + 1;
                byte[] row = new byte[side * side];
                for (int i = 0; i < row.Length; i++) row[i] = byte.MaxValue;
                q.cells[l] = row;
            }
            long[] totals = new long[4];
            foreach (PyramidSection sec in layout.Sections)
            {
                int l = sec.LayerIndex, h = q.half[l], side = 2 * h + 1, sx = sec.SizeX;
                byte[] row = q.cells[l];
                for (int i = 0; i < sec.Count; i++)
                {
                    int cell = sec.FirstCell + i;
                    if (!prog.IsFilled(cell)) continue;
                    int x = sec.MinX + i % sx, z = sec.MinZ + i / sx;
                    if (Math.Abs(x) > h || Math.Abs(z) > h) continue;
                    byte k = (byte)prog.KindOf(cell);
                    if (k > 3) k = 0;
                    row[(x + h) * side + (z + h)] = k;
                    totals[k]++;
                }
            }

            // ---- the scorer's inputs
            EndingDirector dir = EndingDirector.Active;
            q.rules = dir != null && dir.PrestigeTuning != null && dir.PrestigeTuning.rules != null ? dir.PrestigeTuning.rules : PrestigeRules.Defaults();
            int cap = pyr.CapstoneCell;
            bool capped = prog.IsFilled(cap);
            if (s.host)
            {
                q.inputs = PrestigeScorer.CollectInputs(pyr, "", "", capped ? prog.KindOf(cap) : BrickKind.Plain);
                q.activeExact = q.sourcesExact = true;
            }
            else
            {
                int crew = 0;
                foreach (PlayerCarry pc in PlayerCarry.All) if (pc != null) crew++;
                q.inputs = new PrestigeInputs
                {
                    PyramidName = "", CrownedBy = "", SourceCounts = new long[PrestigeSource.Count],
                    Players = new List<PrestigePlayer>(), Carvings = PrestigeScorer.CollectCarvings(pyr),
                    CrewSize = Math.Max(1, crew), SizeScale = layout.TotalCells / 23426.0,
                };
                if (_tableActive >= 0)
                {
                    q.inputs.ActiveSeconds = _tableActive + (now - _tableActiveAt);
                    q.activeExact = true;
                }
                else q.inputs.ActiveSeconds = s.session;
                if (_tableShares != null)
                {
                    for (int i = 0; i < q.inputs.SourceCounts.Length && i < _tableShares.Length; i++)
                        q.inputs.SourceCounts[i] = (long)Math.Round(s.placed * _tableShares[i] / 1000.0);
                    q.sourcesExact = true;
                }
            }
            if (!capped) q.inputs.CapKind = -1;
            if (q.inputs.Carvings == null) q.inputs.Carvings = new List<PrestigeCarving>();
            q.carvings = q.inputs.Carvings;

            // ---- measured rates
            Sample(now, totals, q.carvings.Count);
            Rates(q, s);
            return q;
        }

        private void Sample(float now, long[] totals, long carved)
        {
            if (_kindTotals != null)
            {
                if (_buckets.Count == 0 || now - _buckets[_buckets.Count - 1].start >= 60f) _buckets.Add(new Bucket { start = now });
                Bucket b = _buckets[_buckets.Count - 1];
                for (int k = 0; k < 4; k++) if (totals[k] > _kindTotals[k]) b.placed[k] += totals[k] - _kindTotals[k];
                if (_carvedTotal >= 0 && carved > _carvedTotal) b.carved += carved - _carvedTotal;
                while (_buckets.Count > 45) _buckets.RemoveAt(0);
            }
            _kindTotals = totals;
            _carvedTotal = carved;
        }

        private void Rates(LabInput q, Snapshot s)
        {
            // Only whole minutes count; the running one would read low.
            List<Bucket> full = _buckets.Count > 1 ? _buckets.GetRange(0, _buckets.Count - 1) : new List<Bucket>();
            long any = 0, carved = 0;
            long[] recent = new long[4];
            for (int k = 0; k < 4; k++)
            {
                List<Bucket> busy = full.Where(b => b.placed[k] > 0).ToList();
                if (busy.Count >= 2) _savedRate[k] = busy.Sum(b => b.placed[k]) / (double)busy.Count;
                q.ratePerMin[k] = _savedRate[k];
            }
            foreach (Bucket b in full.Skip(Math.Max(0, full.Count - 10)))
            {
                for (int k = 0; k < 4; k++) { recent[k] += b.placed[k]; any += b.placed[k]; }
                carved += b.carved;
            }
            q.anyRatePerMin = Math.Max(s.bricksPerSec * 60.0, _savedRate.Max());
            q.carveShare = any > 0 ? Math.Min(1.0, (double)carved / any) : 0;
            if (any > 0) q.baselineKind = Array.IndexOf(recent, recent.Max());
            else q.baselineKind = -1;      // nothing placed while Khepri watched: the lab reads it off the layer in work
            List<Bucket> carving = full.Where(b => b.carved > 0).ToList();
            if (carving.Count >= 2) q.carvePerMin = carving.Sum(b => b.carved) / (double)carving.Count;
            q.currentLayer = s.currentLayer;
            Capability cap = Strategy.Capabilities(s);
            q.canMake = cap.canMake;
            q.makeBlocker = cap.blocker;
            q.canCarve = cap.canCarve;
            q.canChisel = cap.canChisel;
            q.unlockAt = cap.unlockAt;
            q.carveAt = cap.carveAt;
            q.chiselAt = cap.chiselAt;
            q.placed = s.placed;
            // one press carves 6 a minute at 16 rpm, a player at a bench about the same
            q.carveDefault = 6 * Math.Max(1, cap.presses + Math.Min(cap.benches, Math.Max(1, q.inputs.CrewSize)));
            q.carvePerMin = Math.Max(q.carvePerMin, cap.canCarve ? q.carveDefault : 0);
            SaveRates(Time.unscaledTime);
            for (int k = 1; k < 4; k++) if (_kindTotals != null && _kindTotals[k] > 0) q.canMake[k] = true;
            if (q.carvings.Count > 0) q.canCarve = true;
        }

        private void LoadRates()
        {
            try
            {
                if (string.IsNullOrEmpty(_ratesPath) || !System.IO.File.Exists(_ratesPath)) return;
                _savedText = System.IO.File.ReadAllText(_ratesPath).Trim();
                string[] parts = _savedText.Split(';');
                for (int k = 0; k < 4 && k < parts.Length; k++)
                    if (double.TryParse(parts[k], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) && v > 0 && v < 5000)
                        _savedRate[k] = v;
            }
            catch { /* a broken file only costs the head start */ }
        }

        private void SaveRates(float now)
        {
            if (string.IsNullOrEmpty(_ratesPath) || now < _nextSave) return;
            _nextSave = now + 60f;
            string text = string.Join(";", _savedRate.Select(v => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
            if (text == _savedText || _savedRate.All(v => v <= 0)) return;
            try { System.IO.File.WriteAllText(_ratesPath, text); _savedText = text; }
            catch { /* read-only folder: keep the rates in memory */ }
        }

        // ---------------------------------------------------------------- client: ask the Architect's Table

        private void AskTable(float now)
        {
            if (ArchitectsTable.Received != _tableSeen)
            {
                _tableSeen = ArchitectsTable.Received;
                if (PrestigeReport.TryParse(ArchitectsTable.LastReportText, out PrestigeReport rep) && rep != null)
                {
                    _tableActive = rep.ActiveSeconds;
                    _tableActiveAt = now;
                }
                if (PrestigePlanner.TryParse(ArchitectsTable.LastGoalsText, out List<PrestigeGoal> goals))
                {
                    var shares = new long[PrestigeSource.Count];
                    bool any = false;
                    foreach (PrestigeGoal g in goals)
                    {
                        if (g.Id == null || !g.Id.StartsWith("work_", StringComparison.Ordinal)) continue;
                        int src = (int)g.Arg;
                        if (src >= 0 && src < shares.Length) { shares[src] = g.Have; any = true; }
                    }
                    if (any) _tableShares = shares;
                }
            }
            if (now < _nextAsk) return;
            _nextAsk = now + 20f;
            foreach (ArchitectsTable t in ArchitectsTable.All)
            {
                if (t == null || !t.Usable) continue;
                t.RequestPlan();     // the game's own request; the host answers it at most every 1.5 s
                break;
            }
        }
    }
}
