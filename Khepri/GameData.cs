using System;
using System.Collections.Generic;
using FishNet.Managing;
using Pyramid.Build;
using Pyramid.Core;
using Pyramid.Data;
using Pyramid.Ending;
using Pyramid.Logistics;
using Pyramid.Monuments;
using Pyramid.Player;
using Pyramid.Training;
using Pyramid.Workers;
using Pyramid.World;
using UnityEngine;

namespace Khepri
{
    // ---------------------------------------------------------------- reader

    /// <summary>
    /// Reads the shop, pyramid and machines from replicated (SyncVar) state only, so it works the same
    /// on a client as on the host. Rates are measured locally from what the client sees.
    /// </summary>
    internal sealed class GameData
    {
        private readonly Dictionary<ItemDefinition, string> _roleCache = new Dictionary<ItemDefinition, string>();

        // rate window
        private readonly Queue<(float t, int placed, double earned)> _samples = new Queue<(float, int, double)>();
        private const float Window = 90f;
        private long _lastCoins = long.MinValue;
        private double _earned;
        private int _lastPlaced = -1;
        private float _sessionStart = -1f;

        /// <summary>The pyramid the last successful Read saw (null while the world is not ready).</summary>
        public PyramidState Pyramid { get; private set; }

        public Snapshot Read()
        {
            var s = new Snapshot();
            Pyramid = null;
            PlayerStats stats = PlayerStats.Local;
            if (stats == null) return Fail(s, "Waiting for your player to spawn");
            NetworkManager nm = stats.NetworkManager;
            if (nm == null || !nm.TryGetInstance<SceneContext>(out SceneContext ctx) || ctx == null)
                return Fail(s, "World not loaded yet");
            PyramidState pyr = ctx.Pyramid;
            ShopService shop = ctx.Shop != null ? ctx.Shop.Service : null;
            if (pyr == null || pyr.Progress == null || shop == null || shop.Catalog == null)
                return Fail(s, "Pyramid or shop not ready yet");

            s.ok = true;
            Pyramid = pyr;
            s.host = stats.IsServerInitialized;
            s.phase = EndingDirector.Active != null ? EndingDirector.Active.Phase.ToString() : "Building";

            // ---- pyramid
            PyramidProgress prog = pyr.Progress;
            PyramidLayout layout = pyr.Layout;
            PyramidDefinition def = pyr.Definition;
            s.placed = prog.TotalPlaced;
            s.totalCells = layout.TotalCells;
            s.finished = prog.Finished;
            s.currentLayer = prog.CurrentLayer;
            s.layerCount = layout.Layers.Count;
            s.completedLayers = shop.CompletedLayers;
            // NextMilestone is an index into the milestone list; publish the brick count it stands for.
            int[] ms = prog.Milestones;
            s.nextMilestone = ms != null && prog.NextMilestone >= 0 && prog.NextMilestone < ms.Length ? ms[prog.NextMilestone] : 0;
            for (int l = 0; l < layout.Layers.Count; l++)
            {
                PyramidLayer layer = layout.Layers[l];
                s.layers.Add(new LayerInfo
                {
                    index = l,
                    cells = layer.CellCount,
                    filled = prog.LayerFilled(l),
                    value = def != null ? def.BrickValue(l) : 1,
                });
            }

            // ---- economy
            if (nm.TryGetInstance<TeamWallet>(out TeamWallet wallet) && wallet != null) s.coins = wallet.Coins;
            s.coinMult = MonumentBuffs.CoinMultiplier;
            s.dryMult = MonumentBuffs.DryMultiplier;
            s.refineMult = MonumentBuffs.RefineMultiplier;
            foreach (MonumentBuffs.Blessing b in MonumentBuffs.Active)
                s.blessings.Add(string.IsNullOrEmpty(b.Title) ? b.Monument : b.Title);
            GameTuning tuning = ctx.GameTuning;
            int perBrick = tuning != null ? Math.Max(1, tuning.coinsPerBrick) : 1;
            s.brickValueNow = (def != null ? def.BrickValue(s.currentLayer) : 1) * perBrick * s.coinMult;

            SampleRates(s);

            // ---- player
            StatsData sd = stats.Data;
            s.speedLv = sd.SpeedLevel;
            s.strengthLv = sd.StrengthLevel;
            PlayerUpgrades myUps = stats.GetComponent<PlayerUpgrades>();
            s.shabti = ShabtiRoster.Active != null ? ShabtiRoster.Active.Count : 0;

            // ---- shop catalog
            ItemDefinition[] all = shop.Catalog.items;
            for (int i = 0; i < all.Length; i++)
            {
                ItemDefinition item = all[i];
                if (item == null) continue;
                bool hammer = shop.IsBlueprint(i);
                if (!hammer && !ShopService.SoldAtStall(item)) continue;
                ShopLock lk = shop.LockOf(i, myUps, out long need);
                if (lk == ShopLock.Hidden) continue;
                bool isUp = item.kind == ItemKind.Upgrade;
                s.items.Add(new ItemInfo
                {
                    i = i,
                    id = item.id,
                    name = item.displayName,
                    desc = string.IsNullOrEmpty(item.shortDescription) ? item.description : item.shortDescription,
                    cat = item.Category.ToString(),
                    kind = item.kind.ToString(),
                    role = isUp ? PersonalRole(item.upgrade) : RoleOf(item),
                    lockState = lk.ToString(),
                    needBricks = need,
                    price = shop.PriceOf(i, myUps),
                    count = isUp ? 0 : shop.TeamCount(i),
                    cap = shop.CapOf(i),
                    upgrade = isUp,
                    upType = isUp ? item.upgrade.ToString() : null,
                    where = hammer ? "Hammer" : "Stall",
                    level = isUp && myUps != null ? myUps.Level(item.upgrade) : 0,
                    maxLevel = isUp ? item.MaxLevel : 0,
                });
            }

            // ---- team upgrades
            if (nm.TryGetInstance<TeamUpgrades>(out TeamUpgrades team) && team != null && team.Data != null)
            {
                foreach (TeamUpgradeEntry e in team.Data.upgrades)
                {
                    if (e == null) continue;
                    s.teamUps.Add(new TeamUpInfo
                    {
                        type = e.type.ToString(),
                        name = e.displayName,
                        desc = e.description,
                        level = team.Level(e.type),
                        max = team.MaxLevel(e.type),
                        price = team.PriceOf(e.type),
                        gate = team.NextLevelGate(e.type),
                    });
                }
            }

            // ---- placed machines by role
            foreach (Placeable p in Placeable.All)
            {
                if (p == null || p.Item == null || p.Mode != PlaceMode.Placed) continue;
                if (p.NetworkObject != null && p.NetworkObject.IsSceneObject) continue;
                string role = RoleOf(p.Item);
                s.roles.TryGetValue(role, out int n);
                s.roles[role] = n + 1;
            }

            foreach (Mold m in Mold.All)
            {
                if (m == null) continue;
                s.molds.total++;
                s.molds.cavities += m.Cavities;
                switch (m.Data.Phase)
                {
                    case MoldPhase.Filling: s.molds.filling++; break;
                    case MoldPhase.Drying: s.molds.drying++; break;
                    default: s.molds.ready++; break;
                }
            }

            foreach (RefineMachine r in RefineMachine.Machines)
            {
                if (r == null) continue;
                s.refiners.Add(new RefinerInfo
                {
                    name = Pretty(r.GetType().Name),
                    input = r.InputKind.ToString(),
                    output = r.OutputKind.ToString(),
                    inCount = r.DisplayInput,
                    inCap = r.InputCapacity,
                    outCount = r.DisplayOutput,
                    outCap = r.OutputCapacity,
                    working = r.Working,
                    secondsPerBrick = r.EffectiveSecondsPerBrick,
                });
            }

            try { s.power = PowerRead.Read(RoleOf, shop.Catalog.items); }
            catch (Exception e) { s.power = null; PowerError(e); }

            return s;
        }

        private float _powerErrorAt = -100f;
        private void PowerError(Exception e)
        {
            if (Time.unscaledTime - _powerErrorAt < 60f) return;
            _powerErrorAt = Time.unscaledTime;
            Debug.LogWarning("[Khepri] Reading the power grid failed: " + e.Message);
        }

        private static Snapshot Fail(Snapshot s, string why)
        {
            s.ok = false;
            s.why = why;
            return s;
        }

        private void SampleRates(Snapshot s)
        {
            float now = Time.unscaledTime;

            // New world / prestige / reload: start over.
            if (_lastPlaced < 0 || s.placed < _lastPlaced - 5)
            {
                _samples.Clear();
                _earned = 0;
                _lastCoins = long.MinValue;
                _sessionStart = now;
            }
            _lastPlaced = s.placed;

            if (_lastCoins != long.MinValue && s.coins > _lastCoins) _earned += s.coins - _lastCoins; // spending is not income
            _lastCoins = s.coins;

            _samples.Enqueue((now, s.placed, _earned));
            while (_samples.Count > 2 && now - _samples.Peek().t > Window) _samples.Dequeue();

            var first = _samples.Peek();
            float dt = now - first.t;
            if (dt >= 5f)
            {
                s.bricksPerSec = Math.Max(0, s.placed - first.placed) / dt;
                s.coinsPerSec = Math.Max(0, _earned - first.earned) / dt;
            }
            s.session = now - _sessionStart;
        }

        // ---------------------------------------------------------------- role classification

        internal static readonly string[] RoleOrder =
            { "Clay", "Dry", "Collect", "Refine", "Gold", "Place", "Train", "Comfort", "Monument", "Power", "Belt", "Fun", "Other" };

        private static readonly (string type, string role)[] RoleByComponent =
        {
            ("MudWheel", "Clay"), ("ClayHopper", "Clay"), ("TreadwheelDrum", "Clay"),
            ("Mold", "Dry"), ("BrickPress", "Dry"), ("AreaDryer", "Dry"),
            ("GearedHand", "Collect"), ("BrickCrate", "Collect"), ("Storehouse", "Collect"), ("Trolley", "Collect"),
            ("GoldCrucible", "Refine"), ("PolishingStone", "Refine"), ("PolishingWheel", "Refine"), ("GlazeKiln", "Refine"),
            ("SiftingTray", "Gold"), ("GoldCradle", "Gold"),
            ("BrickTrebuchet", "Place"), ("SledgeLift", "Place"),
            ("TreadmillStation", "Train"), ("WeightBench", "Train"),
            ("WaterJar", "Comfort"), ("ReedLounger", "Comfort"), ("SunAwning", "Comfort"),
            ("Monument", "Monument"),
        };

        internal string RoleOf(ItemDefinition item)
        {
            if (_roleCache.TryGetValue(item, out string cached)) return cached;
            string role = null;
            if (item.prefab != null)
            {
                var names = new HashSet<string>();
                foreach (Component c in item.prefab.GetComponentsInChildren<Component>(true))
                    if (c != null) names.Add(c.GetType().Name);
                foreach (var (type, r) in RoleByComponent)
                    if (names.Contains(type)) { role = r; break; }
            }
            if (role == null)
            {
                switch (item.Category)
                {
                    case BlueprintCategory.Production: role = "Dry"; break;
                    case BlueprintCategory.Logistics: role = "Collect"; break;
                    case BlueprintCategory.Belts: role = "Belt"; break;
                    case BlueprintCategory.Refinement: role = "Refine"; break;
                    case BlueprintCategory.Training: role = "Train"; break;
                    case BlueprintCategory.Pyramid: role = "Place"; break;
                    case BlueprintCategory.Monuments: role = "Monument"; break;
                    case BlueprintCategory.Power: role = "Power"; break;
                    case BlueprintCategory.Gold: role = "Gold"; break;
                    case BlueprintCategory.FunAndChaos: role = "Fun"; break;
                    default: role = item.kind == ItemKind.Belt ? "Belt" : item.kind == ItemKind.Power ? "Power" : "Other"; break;
                }
            }
            _roleCache[item] = role;
            return role;
        }

        private static string PersonalRole(UpgradeType t)
        {
            switch (t)
            {
                case UpgradeType.HandFan: return "Dry";
                case UpgradeType.ClayBucket: return "Clay";
                case UpgradeType.LongArms: return "Place";
                case UpgradeType.GymGear: return "Train";
                case UpgradeType.ExtraHands: return "Collect";
                default: return "Other";
            }
        }

        private static string Pretty(string typeName)
        {
            var sb = new System.Text.StringBuilder(typeName.Length + 4);
            for (int i = 0; i < typeName.Length; i++)
            {
                if (i > 0 && char.IsUpper(typeName[i]) && !char.IsUpper(typeName[i - 1])) sb.Append(' ');
                sb.Append(typeName[i]);
            }
            return sb.ToString();
        }
    }
}
