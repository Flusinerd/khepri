using System.Collections.Generic;

namespace Khepri
{
    // ---------------------------------------------------------------- snapshot model (serialised to the dashboard)

    internal sealed class Snapshot
    {
        public bool ok;
        public string why;
        public string version;
        public bool host;
        public string phase;
        public double session;          // seconds Khepri has watched this pyramid
        public string goal;
        public string pin;                  // plan id the player follows instead of the goal's pick ("" = the goal decides)

        public long coins;
        public int placed;
        public int totalCells;
        public int currentLayer;        // 0-based
        public int layerCount;
        public int completedLayers;
        public int nextMilestone;
        public bool finished;

        public double bricksPerSec;
        public double coinsPerSec;
        public double brickValueNow;    // coins per mud brick on the current layer, incl. monument buffs

        public int speedLv, strengthLv, shabti;
        public float coinMult = 1, dryMult = 1, refineMult = 1;
        public List<string> blessings = new List<string>();

        public List<LayerInfo> layers = new List<LayerInfo>();
        public List<ItemInfo> items = new List<ItemInfo>();
        public List<TeamUpInfo> teamUps = new List<TeamUpInfo>();
        public Dictionary<string, int> roles = new Dictionary<string, int>();
        public MoldInfo molds = new MoldInfo();
        public List<RefinerInfo> refiners = new List<RefinerInfo>();
        public PowerInfo power;             // shafts, sources, machines and Speed Cogs (null = no power grid in this world)

        public Plan plan;
        public PrestigeView prestige;
        public Guide guide;
    }

    internal sealed class LayerInfo { public int index, cells, filled, value; }

    internal sealed class ItemInfo
    {
        public int i;
        public string id, name, desc, cat, kind, role, lockState, upType, where;
        public long price, needBricks;
        public int count, cap, level, maxLevel;
        public bool upgrade;
    }

    internal sealed class TeamUpInfo
    {
        public string type, name, desc;
        public int level, max;
        public long price, gate;
    }

    internal sealed class MoldInfo { public int total, filling, drying, ready, cavities; }

    internal sealed class RefinerInfo
    {
        public string name, input, output;
        public int inCount, inCap, outCount, outCap;
        public bool working;
        public float secondsPerBrick;
    }

    // ---------------------------------------------------------------- power: what turns, how fast, and what it could do

    internal sealed class PowerInfo
    {
        public List<PowerNet> nets = new List<PowerNet>();
        public List<PowerMachine> machines = new List<PowerMachine>();
        public List<PowerCog> cogs = new List<PowerCog>();
        public List<PowerSpec> specs = new List<PowerSpec>();      // the game's numbers for every powered item, by item id
        public float[] cogMaxRatio;          // highest cog ratio by upgrade level
        public float[] cogMinRatio;          // lowest cog ratio by upgrade level
        public long[] cogUpgradePrice;       // coins to go from level n to n + 1
        public int cogLevelNow;              // the highest cog level the team can buy right now
        public float maxRpm;                 // nothing turns faster (the governor)
        public float quantum = 0.25f;        // rpm steps
    }

    internal sealed class PowerNet
    {
        public int id;                       // the network's anchor tile
        public string status;                // Idle, Running, Overstressed, Jammed, Overspeed
        public float rpm;                    // reference rpm (exponent 0)
        public float maxRpm;                 // what the sources would give with no load limit
        public int capacity, usage;          // stress units
        public bool limited, governed, conflict;
    }

    internal sealed class PowerMachine
    {
        public string id, name, stage;       // stage: the production role (Clay, Dry, Collect, Refine, Gold, Place, ...)
        public bool source;
        public int net = -1;                 // -1: not on a shaft
        public float rpm, exp;               // turning now; exponent against the network's reference rpm
        public int stress;                   // stress it uses now (a source: capacity it gives)
        public float speed;                  // the game's speed factor now
        // the game's spec for this machine
        public int perRpm;                   // stress per rpm (a source: capacity per rpm)
        public float rpmRef, rpmCap, minRpm, boost, baseRpm;
        public bool requiresPower, driven;
        public float nominalRpm, capMult = 1f; // sources
    }

    internal sealed class PowerCog
    {
        public int key, net;
        public float ratio, minRatio, maxRatio, inRpm, outRpm;
        public int level, maxLevel;
        public long upgradePrice;
        public string drive;                 // Undriven, Driven, Loop, Conflict
        public int capacity, capacityOut;
        public bool live;
    }

    internal sealed class PowerSpec
    {
        public string id, name;
        public bool source;
        public int perRpm;
        public float baseRpm, rpmRef, rpmCap, minRpm, boost;
        public bool requiresPower, driven;
    }
}
