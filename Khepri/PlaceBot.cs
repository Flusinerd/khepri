using System;
using System.Collections.Generic;
using System.Reflection;
using Pyramid.Build;
using Pyramid.Engrave;
using Pyramid.Logistics;
using Pyramid.Player;
using Pyramid.World;
using UnityEngine;
#if HARMONY
using HarmonyLib;
#endif

namespace Khepri
{
    /// <summary>
    /// Plan-aware placing. You still walk up and hold the place button; Khepri steers what that does:
    ///  - the aim skips cells that nothing in your hands belongs in (wrong kind for the edge, no frieze, ...),
    ///  - the brick the followed plan wants for the aimed cell is put on top of your stack before it goes in,
    ///  - with gloves, a click only spreads to neighbouring cells its bricks fit; otherwise it places one,
    ///  - pushing a trolley, the aim skips cells its next brick does not belong in (the trolley always places its
    ///    best brick, nobody can pick another).
    /// It only changes which cell and which brick your own client asks for: the server checks the request as
    /// always, so it works the same as host or client. Without a plan from the guide it does nothing.
    /// </summary>
    internal sealed class PlaceBot
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo FCell = typeof(PlayerActions).GetField("_cell", Inst);
        private static readonly FieldInfo FChoice = typeof(PlayerActions).GetField("_placeCountChoice", Inst);
        private static readonly FieldInfo FWheel = typeof(PlayerActions).GetField("wheelSetsPlaceCount", Inst);
        private static readonly FieldInfo FNet = typeof(PlayerActions).GetField("netTuning", Inst);
        private static readonly PropertyInfo PSpread = typeof(PlayerActions).GetProperty("MultiPlaceSpread", Inst);
        private static readonly MethodInfo MNextEngraving = typeof(Trolley).GetMethod("NextEngravingOf", Inst);
        private static FieldInfo _fTolerance;

        private static PlaceBot _inst;      // the patches are static: they reach the bot through this

        private readonly BotSettings S;
        private readonly Action<string> _log;
        private bool _patched, _patchFailed, _on;
        private PlayerActions _actor;

        // ---- the plan
        private PrestigeView _view;
        private bool _strict, _friezeOnly, _goldEdge;
        private PlacePlan _plan;
        public bool GuideOff;               // the guide is switched off in the config: there never is a plan

        // ---- the pyramid's cells: layer and edge-or-inside, by cell index
        private PyramidLayout _layout;
        private int[] _cellLayer;
        private bool[] _cellRing;
        private int[][] _layerInside;       // the inside cells of each layer

        // ---- inside bricks placed since the plan was scored: the live count, read at most once a frame per layer,
        // plus this player's own places the server has not confirmed yet (a client sees them a moment later)
        private PyramidState _pyr;
        private int[] _liveInside = new int[0], _liveFrame = new int[0];
        private readonly List<(int cell, int layer, int kind, float at)> _pending = new List<(int, int, int, float)>();
        private readonly List<int> _extraKinds = new List<int>();
        private readonly Dictionary<int, int> _taken = new Dictionary<int, int>();

        // ---- the hands, read once a frame
        private readonly List<EngraveCarry.HandBrick> _choices = new List<EngraveCarry.HandBrick>();
        private readonly List<HeldBrick> _held = new List<HeldBrick>();
        private int _handsFrame = -1;

        // ---- "does anything in the hands fit this layer's inside / edge / hole", cached for the frame
        private int[] _verdictStamp = new int[0];
        private bool[] _verdict = new bool[0];
        private int _stamp = 1;

        // ---- the aim filter
        private readonly Func<int, bool> _filter;
        private PyramidState _aimPyramid;
        private Vector3 _aimEye, _aimDir, _aimFeet;
        private float _aimCone, _aimRange;
        private int _blockedCell = -1, _blockedFrame = -100;
        private float _blockedScore;

        // ---- the trolley: its own cell filter, and the brick it places next
        private readonly Func<int, bool> _trolleyFilter;
        private Func<int, bool> _trolleyExclude;
        private Trolley _trolley;
        private HeldBrick _trolleyBrick;
        private bool _aimTrolley, _inTrolleyFind;
        private int _trolleyFrame = -100, _trolleyCell = -1, _trolleyCellFrame = -100;

        private readonly List<int> _extraCells = new List<int>();
        private readonly int[] _uncarved = new int[4];
        private int _skippedCell = -1;
        private float _skippedAt = -100f;
        private int _lastCell = -1;
        private string _lastPick;

        private struct PlaceState { public bool restore; public object choice, wheel; }

        public PlaceBot(BotSettings s, Action<string> log)
        {
            S = s;
            _log = log;
            _filter = Excluded;
            _trolleyFilter = TrolleyExcluded;
            _inst = this;
        }

        // ------------------------------------------------------------------ the plan, from the guide

        /// <summary>Called with every snapshot: the view the guide scored last (null = none).</summary>
        public void SetPlan(PrestigeView pv)
        {
            if (ReferenceEquals(pv, _view) && _strict == S.PlaceStrictInside && _friezeOnly == S.PlaceFriezeOnly && _goldEdge == S.PlaceGoldEdgeOnly) return;
            _view = pv;
            _strict = S.PlaceStrictInside;
            _friezeOnly = S.PlaceFriezeOnly;
            _goldEdge = S.PlaceGoldEdgeOnly;
            _plan = PlacePlan.From(pv, _strict, _friezeOnly, _goldEdge);
            if (_plan != null && pv.innerHave != null) _plan.spent = Spent;
            _stamp++;
        }

        // ------------------------------------------------------------------ overlay card

        public Line Tick(PlayerActions actor, bool on)
        {
            _actor = actor;
            if (on && !_patched && !_patchFailed) Patch();
            _on = on && _patched;

            PlayerCarry carry = actor.Carry;
            PyramidState pyr = actor.Ctx != null ? actor.Ctx.Pyramid : null;
            if (pyr != null && _trolley != null && Time.frameCount - _trolleyFrame <= 2) return TrolleyCard(pyr, on);
            if (carry == null || pyr == null || carry.Hands != HandsKind.Bricks) return null;

            int aim = PlayerActions.LocalPlaceCell;
            bool blocked = Time.frameCount - _blockedFrame <= 2;
            bool skipped = Time.unscaledTime - _skippedAt < 1.5f;
            if (aim < 0 && !blocked && !skipped) return null;        // not at the pyramid: stay out of the window

            if (!on) return Line.Off("Placing");
            if (_patchFailed) return Line.Warn("Placing", "could not hook the game's placing (new game version?): bricks go where you aim");
            if (_plan == null)
                return Line.Info("Placing", GuideOff ? "the guide is off ([Planner] Enabled): bricks go where you aim" : "waiting for the guide's plan: bricks go where you aim");
            if (!EnsureLayout(pyr)) return null;

            if (aim >= 0 && aim < _cellLayer.Length && !pyr.IsCapstone(aim))
            {
                int layer = _cellLayer[aim];
                Zone zone = ZoneOf(pyr, aim);
                if (aim != _lastCell || Time.frameCount != _handsFrame)
                {
                    ReadHands(carry);
                    int i = BestFor(layer, zone);
                    _lastCell = aim;
                    _lastPick = i >= 0 ? PlacePlan.Describe(_held[i]) : null;
                }
                if (_lastPick != null)
                    return Line.Active("Placing", $"layer {layer + 1} {PlacePlan.ZoneName(zone)} · {_lastPick} brick\nplan: {_plan.title}");
            }

            int cell = blocked ? _blockedCell : skipped ? _skippedCell : -1;
            if (cell >= 0 && cell < _cellLayer.Length)
            {
                int layer = _cellLayer[cell];
                Zone zone = ZoneOf(pyr, cell);
                ReadHands(carry);
                return Line.Warn("Placing", $"holding back: the {PlacePlan.ZoneName(zone)} of layer {layer + 1} takes {_plan.Wants(layer, zone)}, you carry {Carried()}\nplan: {_plan.title}");
            }
            return null;
        }

        /// <summary>The card while placing from a trolley: what its next brick is, and where it is held back.</summary>
        private Line TrolleyCard(PyramidState pyr, bool on)
        {
            if (_trolley.DisplayCount <= 0) return null;
            int aim = Time.frameCount - _trolleyCellFrame <= 2 ? _trolleyCell : -1;
            bool blocked = Time.frameCount - _blockedFrame <= 2;
            if (aim < 0 && !blocked) return null;
            if (!on) return Line.Off("Placing");
            if (_patchFailed) return Line.Warn("Placing", "could not hook the game's placing (new game version?): bricks go where you aim");
            if (_plan == null || !EnsureLayout(pyr)) return null;
            string brick = PlacePlan.Describe(_trolleyBrick);
            if (aim >= 0 && aim < _cellLayer.Length && !pyr.IsCapstone(aim))
                return Line.Active("Placing", $"trolley · layer {_cellLayer[aim] + 1} {PlacePlan.ZoneName(ZoneOf(pyr, aim))} · {brick} brick\nplan: {_plan.title}");
            int cell = _blockedCell;
            if (!blocked || cell < 0 || cell >= _cellLayer.Length) return null;
            int layer = _cellLayer[cell];
            Zone zone = ZoneOf(pyr, cell);
            return Line.Warn("Placing", $"holding back: the {PlacePlan.ZoneName(zone)} of layer {layer + 1} takes {_plan.Wants(layer, zone)}, the trolley's next brick is {brick}\nplan: {_plan.title}");
        }

        /// <summary>The local player is gone (menu, loading): nothing to guard.</summary>
        public void Idle()
        {
            _actor = null;
            _on = false;
        }

        public void Dispose()
        {
#if HARMONY
            try { _harmony?.UnpatchSelf(); } catch { /* shutting down */ }
#endif
            if (ReferenceEquals(_inst, this)) _inst = null;
        }

        private string Carried()
        {
            var seen = new List<string>();
            foreach (HeldBrick b in _held)
            {
                string d = PlacePlan.Describe(b);
                if (!seen.Contains(d)) seen.Add(d);
                if (seen.Count == 3) break;
            }
            return seen.Count == 0 ? "nothing" : string.Join(", ", seen);
        }

        // ------------------------------------------------------------------ cells and hands

        private bool EnsureLayout(PyramidState pyr)
        {
            _pyr = pyr;
            PyramidLayout layout = pyr.Layout;
            if (layout == null) return false;
            if (ReferenceEquals(layout, _layout) && _cellLayer != null && _cellLayer.Length == layout.TotalCells) return true;
            int total = layout.TotalCells;
            var layerOf = new int[total];
            var ring = new bool[total];
            foreach (PyramidSection sec in layout.Sections)
            {
                int l = sec.LayerIndex, h = layout.LayerHalfExtent(l), sx = Math.Max(1, sec.SizeX);
                for (int i = 0; i < sec.Count; i++)
                {
                    int cell = sec.FirstCell + i;
                    if (cell < 0 || cell >= total) continue;
                    int x = sec.MinX + i % sx, z = sec.MinZ + i / sx;
                    layerOf[cell] = l;
                    ring[cell] = Math.Abs(x) >= h || Math.Abs(z) >= h;
                }
            }
            _layout = layout;
            _cellLayer = layerOf;
            _cellRing = ring;
            int n = layout.Layers.Count;
            var inside = new List<int>[n];
            for (int l = 0; l < n; l++) inside[l] = new List<int>();
            for (int c = 0; c < total; c++) if (!ring[c] && layerOf[c] >= 0 && layerOf[c] < n) inside[layerOf[c]].Add(c);
            _layerInside = new int[n][];
            for (int l = 0; l < n; l++) _layerInside[l] = inside[l].ToArray();
            _liveInside = new int[n * 4];
            _liveFrame = new int[n];
            for (int l = 0; l < n; l++) _liveFrame[l] = -1;
            _pending.Clear();
            int slots = layout.Layers.Count * 3;
            _verdictStamp = new int[slots];
            _verdict = new bool[slots];
            _stamp++;
            return true;
        }

        /// <summary>Inside bricks of a kind that went into a layer since the plan was scored.</summary>
        private int Spent(int layer, int kind)
        {
            PyramidState pyr = _pyr;
            int[] have = _view?.innerHave;
            if (pyr == null || have == null || _layerInside == null || layer < 0 || layer >= _layerInside.Length || layer * 4 + 3 >= have.Length) return 0;
            PyramidProgress prog = pyr.Progress;
            if (_liveFrame[layer] != Time.frameCount)
            {
                _liveFrame[layer] = Time.frameCount;
                for (int k = 0; k < 4; k++) _liveInside[layer * 4 + k] = 0;
                foreach (int c in _layerInside[layer])
                {
                    if (!prog.IsFilled(c)) continue;
                    int k = (int)prog.KindOf(c);
                    _liveInside[layer * 4 + (k < 0 || k > 3 ? 0 : k)]++;
                }
            }
            int n = Math.Max(0, _liveInside[layer * 4 + kind] - have[layer * 4 + kind]);
            float now = Time.unscaledTime;
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var p = _pending[i];
                if (now - p.at > 2f || prog.IsFilled(p.cell)) { _pending.RemoveAt(i); continue; }   // confirmed (counted live) or lost
                if (p.layer == layer && p.kind == kind) n++;
            }
            return n;
        }

        private void Pending(PyramidState pyr, int cell, int kind)
        {
            if (cell < 0 || cell >= _cellLayer.Length || _cellRing[cell] || pyr.Progress.IsHole(cell)) return;
            _pending.Add((cell, _cellLayer[cell], kind, Time.unscaledTime));
        }

        private Zone ZoneOf(PyramidState pyr, int cell) => pyr.Progress.IsHole(cell) ? Zone.Hole : _cellRing[cell] ? Zone.Ring : Zone.Inner;

        /// <summary>Every different brick in the hands (kind, carving), as the game lists them for the stack's top.</summary>
        private void ReadHands(PlayerCarry carry)
        {
            _handsFrame = Time.frameCount;
            _stamp++;
            _held.Clear();
            EngraveCarry.TopChoices(carry, _choices);
            foreach (EngraveCarry.HandBrick b in _choices)
                _held.Add(new HeldBrick { kind = Mathf.Clamp((int)b.Kind, 0, 3), carved = b.Engraving != 0, frieze = b.Engraving != 0 && EngraveVisuals.IsFrieze(b.Engraving) });
        }

        private int BestFor(int layer, Zone zone)
        {
            int best = -1, score = 0;
            for (int i = 0; i < _held.Count; i++)
            {
                int s = _plan.Fit(layer, zone, _held[i]);
                if (s > score) { score = s; best = i; }
            }
            return best;
        }

        private bool AnyFits(int layer, Zone zone)
        {
            int slot = layer * 3 + (int)zone;
            if (slot < 0 || slot >= _verdict.Length) return true;
            if (_verdictStamp[slot] != _stamp)
            {
                _verdictStamp[slot] = _stamp;
                _verdict[slot] = BestFor(layer, zone) >= 0;
            }
            return _verdict[slot];
        }

        /// <summary>True while this player's placing is steered: bot on, a plan known, bricks in the hands.</summary>
        private bool Guarding(PlayerActions actor, out PyramidState pyr, out PlayerCarry carry)
        {
            pyr = null;
            carry = null;
            if (!_on || _plan == null || !ReferenceEquals(actor, _actor)) return false;
            carry = actor.Carry;
            if (carry == null || carry.Hands != HandsKind.Bricks) return false;
            pyr = actor.Ctx != null ? actor.Ctx.Pyramid : null;
            return pyr != null && EnsureLayout(pyr);
        }

        // ------------------------------------------------------------------ the aim: skip cells nothing in the hands fits

        private void BeforeFind(PlayerActions actor, Vector3 eye, Vector3 dir, float cone, float range, ref Func<int, bool> exclude)
        {
            _inTrolleyFind = false;
            if (exclude != null)
            {
                BeforeTrolleyFind(actor, eye, dir, cone, range, ref exclude);
                return;
            }
            if (!Guarding(actor, out PyramidState pyr, out PlayerCarry carry)) return;
            if (_handsFrame != Time.frameCount) ReadHands(carry);
            _aimTrolley = false;
            _aimPyramid = pyr;
            _aimEye = eye;
            _aimDir = dir;
            _aimCone = cone * 1.5f;
            _aimRange = range;
            _aimFeet = actor.transform.position;
            exclude = _filter;
        }

        /// <summary>
        /// A trolley aims with its own filter (cells under its body). Ours is added to it: the trolley places its best
        /// brick, so a cell is skipped when that brick does not belong there.
        /// </summary>
        private void BeforeTrolleyFind(PlayerActions actor, Vector3 eye, Vector3 dir, float cone, float range, ref Func<int, bool> exclude)
        {
            if (!(exclude.Target is Trolley t) || !_on || _plan == null || !ReferenceEquals(actor, _actor)) return;
            PyramidState pyr = actor.Ctx != null ? actor.Ctx.Pyramid : null;
            if (pyr == null || !EnsureLayout(pyr)) return;
            _trolley = t;
            _trolleyFrame = Time.frameCount;
            if (t.DisplayCount <= 0) return;                // empty: the game only shows where it would go
            BrickKind kind = t.DisplayStack.BestKind;
            ushort engraving = 0;
            if (MNextEngraving != null) engraving = (ushort)MNextEngraving.Invoke(t, new object[] { kind });
            _trolleyBrick = new HeldBrick { kind = Mathf.Clamp((int)kind, 0, 3), carved = engraving != 0, frieze = engraving != 0 && EngraveVisuals.IsFrieze(engraving) };
            _aimPyramid = pyr;
            _aimEye = eye;
            _aimDir = dir;
            _aimCone = cone * 1.5f;
            _aimRange = range;
            _aimFeet = actor.transform.position;
            _aimTrolley = true;
            _inTrolleyFind = true;
            _trolleyExclude = exclude;
            exclude = _trolleyFilter;
        }

        private bool TrolleyExcluded(int cell) => _trolleyExclude(cell) || Excluded(cell);

        /// <summary>After a trolley's aim: the cell it settled on, for the card.</summary>
        private void AfterFind(bool found, int cell)
        {
            if (!_inTrolleyFind) return;
            _inTrolleyFind = false;
            _trolleyCell = found ? cell : -1;
            _trolleyCellFrame = Time.frameCount;
        }

        private bool Excluded(int cell)
        {
            PyramidState pyr = _aimPyramid;
            if (pyr == null || cell < 0 || cell >= _cellLayer.Length || pyr.IsCapstone(cell)) return false;
            Zone zone = ZoneOf(pyr, cell);
            if (_aimTrolley ? _plan.Fit(_cellLayer[cell], zone, _trolleyBrick) > 0 : AnyFits(_cellLayer[cell], zone)) return false;

            // Remember the skipped cell the player is looking at, for the card.
            Vector3 to = pyr.CellWorldCenter(cell) - _aimEye;
            float angle = Vector3.Angle(_aimDir, to);
            if (angle <= _aimCone && pyr.InPlaceRange(_aimFeet, cell, _aimRange, 0f))
            {
                float score = angle + to.magnitude * 1.5f;
                if (_blockedFrame != Time.frameCount || score < _blockedScore)
                {
                    _blockedFrame = Time.frameCount;
                    _blockedScore = score;
                    _blockedCell = cell;
                }
            }
            return true;
        }

        // ------------------------------------------------------------------ the place: right brick on top, or none

        /// <summary>False = this place is skipped.</summary>
        private bool BeforePlace(PlayerActions actor, ref PlaceState state)
        {
            if (!Guarding(actor, out PyramidState pyr, out PlayerCarry carry)) return true;
            int cell = FCell != null ? (int)FCell.GetValue(actor) : -1;
            if (cell < 0 || cell >= _cellLayer.Length || pyr.IsCapstone(cell)) return true;      // the capstone is the game's business

            ReadHands(carry);
            int layer = _cellLayer[cell];
            Zone zone = ZoneOf(pyr, cell);
            int i = BestFor(layer, zone);
            if (i < 0) return Skip(cell);

            // Put that brick on top of the stack, the way the game's own "next brick" key does.
            EngraveCarry.HandBrick pick = _choices[i];
            bool carvedTwin = false;
            foreach (EngraveCarry.HandBrick c in _choices) if (c.Kind == pick.Kind && c.Engraving != 0) carvedTwin = true;
            byte pref = (byte)((int)pick.Kind + 1);
            ushort top = pick.Engraving != 0 ? pick.Engraving : carvedTwin ? ushort.MaxValue : (ushort)0;
            carry.GetHandPick(out byte nowPref, out ushort nowTop);
            if (nowPref != pref || nowTop != top) carry.RequestHandPick(pref, top);
            if (!EngraveCarry.TopOf(carry, out EngraveCarry.HandBrick onTop) || onTop.Kind != pick.Kind || onTop.Engraving != pick.Engraving)
                return Skip(cell);                                                               // the stack did not follow: better none than the wrong one

            // Gloves put more bricks into the cells around it: only as many as fit there too.
            int extras = Math.Min(actor.PlaceCount, carry.Bricks) - 1;
            _extraKinds.Clear();
            int placedExtras = 0;
            if (extras > 0)
            {
                int fit = ExtrasThatFit(actor, pyr, carry, cell, pick, extras);
                placedExtras = fit;
                if (fit < extras)
                {
                    if (FChoice == null || FWheel == null) return Skip(cell);
                    state.restore = true;
                    state.choice = FChoice.GetValue(actor);
                    state.wheel = FWheel.GetValue(actor);
                    FChoice.SetValue(actor, 1 + fit);
                    FWheel.SetValue(actor, true);
                }
            }

            // Count what goes in now, so a fast run of places cannot outrun the plan's counts before the server answers.
            Pending(pyr, cell, Mathf.Clamp((int)pick.Kind, 0, 3));
            for (int e = 0; e < Math.Min(placedExtras, Math.Min(_extraCells.Count, _extraKinds.Count)); e++) Pending(pyr, _extraCells[e], _extraKinds[e]);
            return true;
        }

        private bool Skip(int cell)
        {
            _skippedCell = cell;
            _skippedAt = Time.unscaledTime;
            return false;
        }

        private void AfterPlace(PlayerActions actor, PlaceState state)
        {
            if (!state.restore) return;
            FChoice.SetValue(actor, state.choice);
            FWheel.SetValue(actor, state.wheel);
        }

        /// <summary>
        /// How many of the bricks a glove click adds fit the cells they go to, counted from the nearest cell. The
        /// game fills the nearest open cells with uncarved bricks of the placed kind first, then the best uncarved
        /// kind; the count stops at the first brick that does not belong, or once only carved ones are left.
        /// </summary>
        private int ExtrasThatFit(PlayerActions actor, PyramidState pyr, PlayerCarry carry, int cell, EngraveCarry.HandBrick pick, int extras)
        {
            if (FNet == null || PSpread == null) return 0;
            float tolerance, spread;
            try
            {
                object net = FNet.GetValue(actor);
                if (net == null) return 0;
                if (_fTolerance == null) _fTolerance = net.GetType().GetField("rangeTolerance", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (_fTolerance == null) return 0;
                tolerance = (float)_fTolerance.GetValue(net);
                spread = (float)PSpread.GetValue(actor, null);
            }
            catch (Exception) { return 0; }

            if (pyr.CollectExtraCells(cell, actor.transform.position, actor.PlaceRange, tolerance, extras, spread, true, _extraCells) == 0) return extras;
            BrickStack stack = carry.Stack, carved = EngraveCarry.CarvedOfHands(carry);
            for (int k = 0; k < 4; k++) _uncarved[k] = Math.Max(0, stack.Get((BrickKind)k) - carved.Get((BrickKind)k));
            int first = Mathf.Clamp((int)pick.Kind, 0, 3);
            if (pick.Engraving == 0 && _uncarved[first] > 0) _uncarved[first]--;
            int fit = 0;
            _taken.Clear();
            if (ZoneOf(pyr, cell) == Zone.Inner) _taken[_cellLayer[cell] * 4 + first] = 1;     // the clicked cell's brick counts against the plan too
            foreach (int c in _extraCells)
            {
                if (c < 0 || c >= _cellLayer.Length) break;
                int kind = _uncarved[first] > 0 ? first : -1;
                for (int k = 3; k >= 0 && kind < 0; k--) if (_uncarved[k] > 0) kind = k;
                if (kind < 0) break;
                _uncarved[kind]--;
                Zone z = ZoneOf(pyr, c);
                int key = _cellLayer[c] * 4 + kind;
                _taken.TryGetValue(key, out int already);
                if (_plan.Fit(_cellLayer[c], z, new HeldBrick { kind = kind }, z == Zone.Inner ? already : 0) == 0) break;
                if (z == Zone.Inner) _taken[key] = already + 1;
                _extraKinds.Add(kind);
                fit++;
            }
            return fit < _extraCells.Count ? fit : extras;
        }

        // ------------------------------------------------------------------ hooks into the game's own placing

#if HARMONY
        private Harmony _harmony;

        private void Patch()
        {
            try
            {
                MethodInfo find = AccessTools.Method(typeof(PlayerActions), "FindPlaceCell");
                MethodInfo place = AccessTools.Method(typeof(PlayerActions), "DoPlace");
                if (find == null || place == null || FCell == null) throw new MissingMethodException("the game's placing code was not found");
                _harmony = new Harmony("local.khepri.place");
                _harmony.Patch(find, prefix: new HarmonyMethod(typeof(PlaceBot), nameof(FindPrefix)), postfix: new HarmonyMethod(typeof(PlaceBot), nameof(FindPostfix)));
                _harmony.Patch(place, prefix: new HarmonyMethod(typeof(PlaceBot), nameof(PlacePrefix)), postfix: new HarmonyMethod(typeof(PlaceBot), nameof(PlacePostfix)));
                _patched = true;
                _log("Placing guard ready (plan-aware placing)");
            }
            catch (Exception e)
            {
                _patchFailed = true;
                try { _harmony?.UnpatchSelf(); } catch { /* nothing to undo */ }
                _log("Placing guard off: " + e.Message);
            }
        }

        private static void FindPrefix(PlayerActions __instance, Vector3 eye, Vector3 dir, float cone, float range, ref Func<int, bool> exclude)
        {
            PlaceBot bot = _inst;
            if (bot == null) return;
            try { bot.BeforeFind(__instance, eye, dir, cone, range, ref exclude); }
            catch (Exception e) { bot.Fail(e); }
        }

        private static void FindPostfix(bool __result, ref int cell)
        {
            PlaceBot bot = _inst;
            if (bot == null) return;
            try { bot.AfterFind(__result, cell); }
            catch (Exception e) { bot.Fail(e); }
        }

        private static bool PlacePrefix(PlayerActions __instance, out PlaceState __state)
        {
            __state = default;
            PlaceBot bot = _inst;
            if (bot == null) return true;
            try { return bot.BeforePlace(__instance, ref __state); }
            catch (Exception e) { bot.Fail(e); return true; }
        }

        private static void PlacePostfix(PlayerActions __instance, PlaceState __state)
        {
            PlaceBot bot = _inst;
            if (bot == null) return;
            try { bot.AfterPlace(__instance, __state); }
            catch (Exception e) { bot.Fail(e); }
        }
#else
        private void Patch()
        {
            _patchFailed = true;
            _log("Placing guard off: built without BepInEx");
        }
#endif

        /// <summary>An error in a hook must never break the game's placing: log it once and step aside.</summary>
        private void Fail(Exception e)
        {
            if (_patchFailed) return;
            _patchFailed = true;
            _on = false;
            _log("Placing guard switched off after an error: " + e);
        }
    }
}
