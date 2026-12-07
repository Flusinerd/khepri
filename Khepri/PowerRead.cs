using System;
using System.Collections.Generic;
using Pyramid.Data;
using Pyramid.World;
using UnityEngine;

namespace Khepri
{
    /// <summary>
    /// Reads the power grid for the dashboard: every network (rpm, capacity, load), every machine and source on a
    /// socket (its rpm now and the game's own numbers for it) and every Speed Cogs box. Everything read here is
    /// replicated (synced tiles, network states and socket rpm), so it works the same as host or client.
    /// </summary>
    internal static class PowerRead
    {
        /// <summary>JSON has no NaN or infinity.</summary>
        private static float F(float x) => float.IsNaN(x) || float.IsInfinity(x) ? 0f : x;

        public static PowerInfo Read(Func<ItemDefinition, string> roleOf, ItemDefinition[] catalog)
        {
            PowerGrid g = PowerGrid.Active;
            if (g == null) return null;
            PowerTuning t = g.Tuning;
            var p = new PowerInfo();
            var names = new Dictionary<string, ItemDefinition>();
            if (catalog != null)
                foreach (ItemDefinition it in catalog)
                    if (it != null && !string.IsNullOrEmpty(it.id)) names[it.id] = it;

            if (t != null)
            {
                p.maxRpm = t.maxRpm;
                int levels = t.CogsMaxLevel + 1;
                p.cogMaxRatio = new float[levels];
                p.cogMinRatio = new float[levels];
                p.cogUpgradePrice = new long[Math.Max(0, levels - 1)];
                for (int l = 0; l < levels; l++)
                {
                    p.cogMaxRatio[l] = g.CogsMaxRatioOf(l);
                    p.cogMinRatio[l] = g.CogsMinRatioOf(l);
                    if (l < levels - 1) p.cogUpgradePrice[l] = t.CogsUpgradePrice(l);
                }
                if (t.machines != null)
                    foreach (PowerMachineSpec m in t.machines)
                    {
                        if (m == null || string.IsNullOrEmpty(m.itemId)) continue;
                        p.specs.Add(new PowerSpec
                        {
                            id = m.itemId,
                            name = names.TryGetValue(m.itemId, out ItemDefinition d) ? d.displayName : m.itemId,
                            source = m.role == PowerRole.Source,
                            perRpm = m.stressPerRpm, baseRpm = m.baseRpm, rpmRef = m.rpmRef, rpmCap = m.rpmCap,
                            minRpm = m.minRpm, boost = m.boost, requiresPower = m.requiresPower, driven = m.driven,
                        });
                    }
            }
            try { p.cogLevelNow = g.CogsMaxLevelNow; } catch (Exception) { p.cogLevelNow = p.cogMaxRatio != null ? p.cogMaxRatio.Length - 1 : 0; }

            // ---- machines and sources on sockets, and the networks they sit on
            var seen = new HashSet<int>();
            foreach (PowerSocket sock in PowerSocket.All)
            {
                if (sock == null || !sock.Standing) continue;
                PowerMachineSpec spec = sock.Spec;
                var m = new PowerMachine
                {
                    id = sock.ItemId,
                    name = sock.DisplayName,
                    source = sock.Role == PowerRole.Source,
                    rpm = F(sock.Rpm),
                    speed = F(sock.SpeedFactor),
                };
                ItemDefinition item = sock.Placeable != null ? sock.Placeable.Item : null;
                m.stage = item != null ? roleOf(item) : "Other";
                if (spec != null)
                {
                    m.perRpm = spec.stressPerRpm; m.rpmRef = spec.rpmRef; m.rpmCap = spec.rpmCap; m.minRpm = spec.minRpm;
                    m.boost = spec.boost; m.baseRpm = spec.baseRpm; m.requiresPower = spec.requiresPower; m.driven = spec.driven;
                }
                IPowerSource src = sock.Source;
                if (src != null)
                {
                    try { m.nominalRpm = F(src.NominalRpm); m.capMult = F(src.CapacityMultiplier); } catch (Exception) { }
                }

                if (g.TryGetNetworkOf(sock, out PowerNetView v) && v != null && v.Valid)
                {
                    m.net = v.Anchor;
                    foreach (PowerNetEntry e in v.Entries)
                        if (e.Socket == sock) { m.exp = F(e.Exponent); m.stress = e.Su; break; }
                    if (seen.Add(v.Anchor))
                        p.nets.Add(new PowerNet
                        {
                            id = v.Anchor,
                            status = v.State.Status.ToString(),
                            rpm = v.State.RpmQ * 0.25f,
                            maxRpm = F(v.MaxRpm),
                            capacity = v.State.Capacity,
                            usage = v.State.Usage,
                            limited = v.Limited,
                            governed = v.Governed,
                            conflict = v.CogsConflict,
                        });
                }
                p.machines.Add(m);
            }

            // ---- Speed Cogs
            foreach (KeyValuePair<int, PowerTile> kv in g.Tiles)
            {
                if (kv.Value.Piece != PowerPiece.Cogs) continue;
                if (!g.TryGetCogsInfo(kv.Key, out PowerCogsInfo c)) continue;
                p.cogs.Add(new PowerCog
                {
                    key = kv.Key,
                    net = c.Anchor,
                    ratio = F(c.Ratio),
                    minRatio = F(c.MinRatio),
                    maxRatio = F(c.MaxRatio),
                    inRpm = F(c.InRpm),
                    outRpm = F(c.OutRpm),
                    level = c.Level,
                    maxLevel = c.MaxLevel,
                    upgradePrice = c.UpgradePrice,
                    drive = c.Drive.ToString(),
                    capacity = c.Capacity,
                    capacityOut = c.CapacityOut,
                    live = c.Live,
                });
                if (seen.Add(c.Anchor) && g.Nets.TryGetValue(c.Anchor, out PowerNetState st))
                    p.nets.Add(new PowerNet { id = c.Anchor, status = st.Status.ToString(), rpm = st.RpmQ * 0.25f, capacity = st.Capacity, usage = st.Usage });
            }
            return p;
        }
    }
}
