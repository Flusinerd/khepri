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
}
