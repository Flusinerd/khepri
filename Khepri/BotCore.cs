using System;
using System.Collections.Generic;
using Pyramid.Player;
using Pyramid.Training;
using Pyramid.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Khepri
{
    /// <summary>
    /// Drives the local player's mini-games. Everything here goes through the owning client's
    /// own code paths (mode test hooks, UseStation, OnUseTap), so it works the same as host or client;
    /// the server keeps enforcing its usual XP / rate budgets.
    /// </summary>
    public sealed class BotCore : MonoBehaviour
    {
        public BotSettings S = new BotSettings();
        public Action<string> Log = _ => { };
        public string Version = "dev";

        private RunBot _run;
        private WeightsBot _weights;
        private SiftBot _sift;
        private ScrubBot _scrub;
        private PourBot _pour;
        private ScribeBot _scribe;
        private ChiselBot _chisel;
        private PlaceBot _place;
        private ClientEdge _edge;
        private HeatBot _heat;
        private readonly Blower _blow = new Blower();
        private MoldBot _mold;
        private CrucibleBot _crucible;
        private WhipBot _whip;
        private HornCatBot _hornCat;
        private TrebuchetBot _trebuchet;
        private ReEnterBot _reEnter;

        private readonly List<Line> _lines = new List<Line>();
        private Line _guideLine;            // the guide's next step for the window (rebuilt with every snapshot)
        private readonly KhepriUi _ui = new KhepriUi();

        // UI mode: frees the mouse (through the game's own CursorController, like its menus do)
        private bool _uiMode, _uiHeld;
        private CursorController _cursor;
        private float _nextPersist;

        // Planner dashboard
        private DashboardServer _dash;
        private readonly GameData _data = new GameData();
        private readonly PrestigeFeed _feed = new PrestigeFeed();
        private float _nextSnapshot;

        private void Start()
        {
            _run = new RunBot(S, Log);
            _weights = new WeightsBot(S, Log);
            _sift = new SiftBot(S);
            _scrub = new ScrubBot(S, Log);
            _pour = new PourBot(S);
            _scribe = new ScribeBot(S, Log);
            _chisel = new ChiselBot(S);
            _place = new PlaceBot(S, Log);
            _edge = new ClientEdge(S, Log);
            _heat = new HeatBot(S, Log);
            _mold = new MoldBot(S, Log, _blow);
            _crucible = new CrucibleBot(S, _blow);
            _whip = new WhipBot(S, Log);
            _hornCat = new HornCatBot(S, Log);
            _trebuchet = new TrebuchetBot(S, Log);
            _reEnter = new ReEnterBot(S, Log);
            _ui.Rect = new Rect(S.WindowX, S.WindowY, 384f, 100f);

            if (S.Planner)
            {
                _dash = new DashboardServer(S.PlannerPort, Log);
                if (!string.IsNullOrEmpty(S.DataDir)) _feed.RatesPath = System.IO.Path.Combine(S.DataDir, "Khepri.rates.txt");
                if (_dash.Start()) S.PlannerUrl = _dash.Url;
                else { _dash.Dispose(); _dash = null; }
            }
        }

        private void Update()
        {
            HandleKeys();
            _lines.Clear();
            _scribe.HostLimit(IsHost());       // the server's carve limit stays raised for as long as you host

            PlayerActions actor = LocalActor();
            if (actor == null)
            {
                _run.Release();
                _place.Idle();
                _blow.Release();
                _blow.Begin(null);
                if (_uiMode) SetUiMode(false);
                _lines.Add(Line.Info("Waiting", "your player hasn't spawned yet"));
            }
            else
            {
                IPlayerMode mode = actor.Mode;
                bool m = S.Master;
                _edge.Tick();
                Add(_run.Tick(mode, m && S.Running));
                Add(_weights.Tick(mode, m && S.Weights));
                Add(_sift.Tick(mode, m && S.Sift));
                Add(_scrub.Tick(actor, mode, m && S.Scrub));
                Add(_pour.Tick(m && S.Pour));
                Add(_scribe.Tick(actor, mode, m && S.Scribe));
                Add(_chisel.Tick(actor, mode, m && S.Chisel));
                Add(_place.Tick(actor, m && S.Place));
                Add(_reEnter.Tick(actor, mode, m && S.ReEnter));
                Add(_heat.Tick(actor, mode, m && S.Heat));
                _blow.NoLimit = m && S.EdgeBlow;
                _blow.Begin(actor);
                Add(_crucible.Tick(actor, mode, m && S.Crucible));   // the fire first: it gets the one mouth blow
                Add(_mold.Tick(actor, mode, m && S.Mold));
                _blow.End();
                Add(_whip.Tick(actor, mode, m && S.Whip));
                Add(_hornCat.Tick(actor, mode, m && S.Horn, m && S.Cat));
                Add(_trebuchet.Tick(actor, mode, m && S.Trebuchet));
                if (_lines.Count <= 1) _lines.Insert(0, Line.Info("Idle", "walk up to a station and press E - Khepri takes over"));
            }

            if (_dash != null) TickPlanner();
            else { _place.GuideOff = true; _trebuchet.SetBudget(null); }

            if (Time.unscaledTime >= _nextPersist)
            {
                _nextPersist = Time.unscaledTime + 1f;
                S.WindowX = Mathf.Round(_ui.Rect.x);
                S.WindowY = Mathf.Round(_ui.Rect.y);
                S.Persist();
            }
        }

        private void LateUpdate()
        {
            // Fallback if the game's cursor controller wasn't found: keep the cursor free ourselves.
            if (_uiMode && _cursor == null)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void OnDestroy()
        {
            _run?.Release();
            _scribe?.Release();
            _place?.Dispose();
            _edge?.Dispose();
            _blow.Release();
            _mold?.Dispose();
            if (_uiMode) SetUiMode(false);
            _ui.Dispose();
            _dash?.Dispose();
        }

        private void Add(Line line)
        {
            if (line != null) _lines.Add(line);
        }

        /// <summary>The guide in one card for the in-game window: what to do next, the plan it belongs to, the time bonus.</summary>
        private static Line GuideLine(Snapshot s)
        {
            Guide g = s.guide;
            if (g == null || !s.ok || g.next.Count == 0) return null;
            using (InvariantScope.Enter())
            {
                GuideAction a = g.next[0];
                PrestigeView p = s.prestige != null && s.prestige.ready ? s.prestige : null;
                var d = new List<string>();
                if (g.planId != null) d.Add($"Plan: {g.title} · {Strategy.Short(g.planTotal)} ({g.planGrade}){(g.pinned ? " · your pick" : "")}");
                if (p != null && p.tierLeft > 0) d.Add($"{p.tier} x{p.tierMult:0.##} · {Planner.Dur(p.tierLeft)} left");
                if (g.next.Count > 1) d.Add("Then: " + g.next[1].title);
                string title = a.title.Length > 30 ? a.title.Substring(0, 29).TrimEnd() + "…" : a.title;
                return new Line
                {
                    Title = "Next: " + title,
                    Detail = string.Join("\n", d),
                    Tone = a.tone == "danger" || a.tone == "warn" ? Tone.Warn : Tone.Info,
                    Bar = a.need > 1 ? Mathf.Clamp01((float)a.have / a.need) : -1f,
                    Tag = p != null ? $"{p.grade} {Strategy.Short(p.total)}" : "GUIDE",
                };
            }
        }

        /// <summary>A plan id as the dashboard sends it: short, lower-case letters and digits (or empty for "the goal decides").</summary>
        private static bool IsPlanId(string id)
        {
            if (id.Length > 16) return false;
            foreach (char ch in id)
                if (!(ch >= 'a' && ch <= 'z') && !(ch >= '0' && ch <= '9')) return false;
            return true;
        }

        private void TickPlanner()
        {
            while (_dash.Commands.TryDequeue(out var c))
            {
                if (c.cmd == "plan")
                {
                    string id = c.arg == null || c.arg == "auto" ? "" : c.arg;
                    if (id != S.PlannerPlan && IsPlanId(id))
                    {
                        S.PlannerPlan = id;
                        Log(id.Length == 0 ? "Planner follows the goal again" : "Planner follows plan: " + id);
                        _nextSnapshot = 0f;
                    }
                }
                else if (c.cmd == "goal" && Array.IndexOf(Planner.Goals, c.arg) >= 0)
                {
                    if (S.PlannerPlan.Length > 0) { S.PlannerPlan = ""; _nextSnapshot = 0f; }   // picking a goal hands the choice back to it
                    if (c.arg != S.PlannerGoal)
                    {
                        S.PlannerGoal = c.arg;
                        Log("Planner goal: " + Planner.TitleOf(c.arg));
                        _nextSnapshot = 0f;
                    }
                }
            }
            if (Time.unscaledTime < _nextSnapshot) return;
            _nextSnapshot = Time.unscaledTime + 1f;
            Snapshot snap;
            try
            {
                snap = _data.Read();
                snap.plan = Planner.Make(snap, S.PlannerGoal);
                if (snap.ok && _data.Pyramid != null) snap.prestige = _feed.Tick(_data.Pyramid, snap, S.PlannerGoal, S.PlannerPlan, Log);
                snap.guide = Strategy.Make(snap, S.PlannerGoal);
                _guideLine = GuideLine(snap);
                _place.SetPlan(snap.ok ? snap.prestige : null);
                _trebuchet.SetBudget(snap.ok ? snap.prestige : null);
            }
            catch (Exception e)
            {
                snap = new Snapshot { ok = false, why = "Read failed: " + e.Message };
                _guideLine = null;
                _place.SetPlan(null);
                _trebuchet.SetBudget(null);
                if (Time.unscaledTime > _nextReadError) { _nextReadError = Time.unscaledTime + 30f; Log("Planner read failed: " + e); }
            }
            snap.version = Version;
            snap.goal = S.PlannerGoal;
            snap.pin = S.PlannerPlan;
            _dash.PublishState(Newtonsoft.Json.JsonConvert.SerializeObject(snap));
        }

        private float _nextReadError;

        internal static PlayerActions LocalActor()
        {
            PlayerStats stats = PlayerStats.Local;
            if (stats == null) return null;
            PlayerActions actor = stats.GetComponent<PlayerActions>();
            return actor != null ? actor : null;
        }

        internal static bool IsHost()
        {
            PlayerStats stats = PlayerStats.Local;
            return stats != null && stats.IsServerInitialized;
        }

        // ------------------------------------------------------------------ input

        private void HandleKeys()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            Toggle(kb, S.MasterKey, ref S.Master, "All bots");
            Toggle(kb, S.RunningKey, ref S.Running, "Treadmill/wheel");
            Toggle(kb, S.WeightsKey, ref S.Weights, "Weights");
            Toggle(kb, S.SiftKey, ref S.Sift, "Sift");
            Toggle(kb, S.ScrubKey, ref S.Scrub, "Scrub");
            Toggle(kb, S.PourKey, ref S.Pour, "Pour");
            Toggle(kb, S.ScribeKey, ref S.Scribe, "Scribe");
            Toggle(kb, S.ChiselKey, ref S.Chisel, "Chisel");
            Toggle(kb, S.PlaceKey, ref S.Place, "Placing guard");
            if (Pressed(kb, S.OverlayKey))
            {
                S.ShowOverlay = !S.ShowOverlay;
                if (!S.ShowOverlay && _uiMode) SetUiMode(false);
            }
            if (Pressed(kb, S.UiKey))
            {
                if (!S.ShowOverlay) S.ShowOverlay = true;
                _uiHeld = false;          // the toggle takes over: letting go of the hold key no longer ends it
                SetUiMode(!_uiMode);
            }
            // Hold to free the mouse: on while the key is down, off when it is let go (or focus is lost).
            if (S.UiHoldKey != Key.None && S.ShowOverlay && !_uiMode && kb[S.UiHoldKey].wasPressedThisFrame && LocalActor() != null)
            {
                _uiHeld = true;
                SetUiMode(true, quiet: true);
            }
            else if (_uiHeld && (!kb[S.UiHoldKey].isPressed || !Application.isFocused))
            {
                _uiHeld = false;
                SetUiMode(false, quiet: true);
            }
        }

        private static bool Pressed(Keyboard kb, Key key) => key != Key.None && kb[key].wasPressedThisFrame;

        private void Toggle(Keyboard kb, Key key, ref bool flag, string name)
        {
            if (!Pressed(kb, key)) return;
            flag = !flag;
            Log(name + (flag ? " ON" : " OFF"));
        }

        private void SetUiMode(bool on, bool quiet = false)
        {
            if (!on) _uiHeld = false;
            if (on == _uiMode) return;
            _uiMode = on;
            if (_cursor == null) _cursor = FindAnyObjectByType<CursorController>();
            if (_cursor != null)
            {
                if (on) _cursor.Push(this);
                else _cursor.Pop(this);
            }
            else if (!on)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (!quiet) Log(on ? "UI mode: mouse free (game input paused)" : "UI mode off");
        }

        // ------------------------------------------------------------------ overlay

        private void OnGUI()
        {
            if (!S.ShowOverlay) return;
            bool interactive = _uiMode || Cursor.visible; // also clickable while a game menu has the cursor
            _ui.Draw(S, _lines, S.GuideCard ? _guideLine : null, IsHost(), _uiMode, _uiHeld, interactive, Log);
        }
    }
}
