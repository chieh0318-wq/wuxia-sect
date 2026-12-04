using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    [Serializable]
    public sealed class StrongholdRecord
    {
        public string nodeId;
        public string ownerFaction; // "player" or faction.id
        public int scale;
        public string[] buildingIds = Array.Empty<string>();
    }

    [Serializable]
    internal sealed class ResourceNodeCatalog
    {
        public RegionalResourceNode[] nodes;
    }

    [Serializable]
    internal sealed class RegionalResourceNode
    {
        public string id, name, kind, parentNode, parentFaction, desc;
        public int silverPerXun, foodPerXun, materialsPerXun, healBonus, neigongPct, guardCount = 3;
        public float guardDifficulty = 1.0f;
    }

    public sealed partial class StoryProgress
    {
        /// <summary>v1129: per-stronghold courtyard layouts (player home, player conquered towns, and living AI strongholds).</summary>
        public StrongholdRecord[] strongholds = Array.Empty<StrongholdRecord>();
        public string activeStronghold = "";
        public string heroStationNode = "";
        /// <summary>v1129: owner overrides for regional resource nodes (id -> 1 = player, 0 = default parent faction).</summary>
        public StoryValue[] playerResourceNodes = Array.Empty<StoryValue>();
    }

    public sealed partial class GameState
    {
        private static ResourceNodeCatalog resourceCatalog;
        internal static RegionalResourceNode[] RegionalResources =>
            (resourceCatalog ??= M2Data.Load<ResourceNodeCatalog>("resource_nodes"))?.nodes ?? Array.Empty<RegionalResourceNode>();

        internal string ActiveStrongholdId => string.IsNullOrEmpty(Story.activeStronghold) ? StartNode : Story.activeStronghold;
        internal string HeroStationId => string.IsNullOrEmpty(Story.heroStationNode) ? StartNode : Story.heroStationNode;

        internal string[] OwnedStrongholds()
        {
            var list = new List<string> { StartNode };
            foreach (string id in Story.heldNodes ?? Array.Empty<string>())
                if (!string.IsNullOrEmpty(id) && !list.Contains(id)) list.Add(id);
            return list.ToArray();
        }

        internal StrongholdRecord GetOrCreateStronghold(string nodeId, string ownerFaction = "player")
        {
            Story.strongholds ??= Array.Empty<StrongholdRecord>();
            var rec = Story.strongholds.FirstOrDefault(s => s != null && s.nodeId == nodeId);
            if (rec != null) return rec;
            rec = new StrongholdRecord
            {
                nodeId = nodeId,
                ownerFaction = ownerFaction,
                scale = nodeId == StartNode ? SectScale : 0,
                buildingIds = nodeId == StartNode
                    ? Buildings.Select(b => b?.id ?? "").ToArray()
                    : SeedInitialAiBuildings(ownerFaction)
            };
            Story.strongholds = Story.strongholds.Append(rec).ToArray();
            return rec;
        }

        private string[] SeedInitialAiBuildings(string factionId)
        {
            var arr = new string[Buildings.Length];
            // Every stronghold starts with a core hall/headquarters + quarters + 2-3 characteristic structures
            if (arr.Length > 1) arr[1] = "council";
            if (arr.Length > 3) arr[3] = "quarters";
            if (arr.Length > 4) arr[4] = "yard";
            if (arr.Length > 6) arr[6] = "field";
            if (arr.Length > 8) arr[8] = factionId is "yanbang" or "sute" or "nongchao" ? "workshop" : "teahouse";
            return arr;
        }

        /// <summary>Saves current courtyard Buildings into its StrongholdRecord and loads target owned stronghold.</summary>
        internal bool SwitchActiveStronghold(string targetNodeId)
        {
            if (string.IsNullOrEmpty(targetNodeId) || !OwnedStrongholds().Contains(targetNodeId)) return false;
            string prevId = ActiveStrongholdId;
            if (prevId == targetNodeId) return true;

            var prevRec = GetOrCreateStronghold(prevId, "player");
            prevRec.buildingIds = Buildings.Select(b => b?.id ?? "").ToArray();
            prevRec.scale = prevId == StartNode ? SectScale : prevRec.scale;

            var nextRec = GetOrCreateStronghold(targetNodeId, "player");
            Story.activeStronghold = targetNodeId;
            var byId = Data.Buildings.ToDictionary(b => b.id);
            for (int i = 0; i < Buildings.Length; i++)
            {
                string bid = nextRec.buildingIds != null && i < nextRec.buildingIds.Length ? nextRec.buildingIds[i] : "";
                Buildings[i] = !string.IsNullOrEmpty(bid) && byId.TryGetValue(bid, out var bd) ? bd : null;
            }
            return true;
        }

        internal void RelocateHero(string targetNodeId)
        {
            if (string.IsNullOrEmpty(targetNodeId) || !OwnedStrongholds().Contains(targetNodeId)) return;
            Story.heroStationNode = targetNodeId;
        }

        /// <summary>When player conquers an AI stronghold, inherit whatever buildings the living AI built there!</summary>
        internal void ClaimStrongholdFromAI(string nodeId, string previousFactionId)
        {
            var rec = GetOrCreateStronghold(nodeId, previousFactionId);
            rec.ownerFaction = "player";
            OnPlayerConquered(nodeId); // v1129 S: the node leaves the living AI realm (income, wars, 包圍網)
            // Also automatically claim any regional resource nodes tethered to this conquered stronghold!
            foreach (var res in RegionalResources.Where(r => r.parentNode == nodeId))
                SetResourceOwnerPlayer(res.id, true);
        }

        /// <summary>#10: Demolish a building in the active stronghold, returning 50% silver &amp; materials.</summary>
        internal (bool ok, int refundSilver, int refundMaterials, string msg) DemolishBuilding(int slot)
        {
            if (slot < 0 || slot >= Buildings.Length || Buildings[slot] == null)
                return (false, 0, 0, "此處無可拆除建築。");
            var b = Buildings[slot];
            if (b.id == "council")
                return (false, 0, 0, "議事堂為據點政務核心，不可拆除。");
            int refundSilver = Mathf.Max(2, Mathf.RoundToInt(b.cost.silver * 0.5f));
            int refundMat = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(b.cost.materials, Footprint(b) * 2) * 0.5f));
            Buildings[slot] = null;
            // Remove any pending construction record at this slot
            if (Story.constructionPb != null)
                Story.constructionPb = Story.constructionPb.Where(c => c == null || c.slot != slot).ToArray();
            // Sync active stronghold record
            var rec = GetOrCreateStronghold(ActiveStrongholdId, "player");
            rec.buildingIds = Buildings.Select(x => x?.id ?? "").ToArray();
            Silver += refundSilver;
            Story.materials += refundMat;
            return (true, refundSilver, refundMat, $"已拆除【{b.name}】，返還銀兩 +{refundSilver}、建材 +{refundMat}。");
        }

        // ── #14 Regional Resource Nodes ──

        internal bool PlayerOwnsResource(string resId) => ValueOf(Story.playerResourceNodes, resId) > 0 ||
            RegionalResources.Any(res => res.id == resId && HoldsNode(res.parentNode));

        internal void GrantHomeResources()
        {
            foreach (var res in RegionalResources.Where(r => r.parentNode == StartNode))
                SetResourceOwnerPlayer(res.id, true);
        }

        internal BattleRequest ResourceRaidRequest(RegionalResourceNode res, MapFaction holder)
        {
            string foeName = holder != null ? $"{holder.Label}守衛" : "資源點守衛";
            var request = BattleRequest.MapAssault(foeName, $"{res.name}守將", holder?.PortraitId ?? "", 0.75f);
            if (holder != null)
                request.enemyPeople = FactionCombatRoster(holder).Skip(1).Take(request.enemyCount).ToArray();
            request.ground = BattleGround.Road;
            return request;
        }

        internal void WinResourceRaid(RegionalResourceNode res, MapFaction holder)
        {
            SetResourceOwnerPlayer(res.id, true);
            if (holder != null) ShiftAttitude(holder, -10);
        }

        internal void SetResourceOwnerPlayer(string resId, bool owned) =>
            SetValue(ref Story.playerResourceNodes, resId, owned ? 1 : 0, false);

        /// <summary>Shortest BFS hop count from current PartyNode or any owned stronghold to this resource's parentNode.</summary>
        internal int ResourceHopDistance(RegionalResourceNode res)
        {
            if (res == null || string.IsNullOrEmpty(res.parentNode)) return 99;
            var map = WorldMapData.Load();
            var origins = new HashSet<string>(OwnedStrongholds());
            if (!string.IsNullOrEmpty(PartyNode)) origins.Add(PartyNode);
            if (origins.Contains(res.parentNode)) return 0;

            var visited = new Dictionary<string, int>();
            var q = new Queue<string>();
            foreach (string o in origins)
            {
                if (string.IsNullOrEmpty(o) || visited.ContainsKey(o)) continue;
                visited[o] = 0;
                q.Enqueue(o);
            }
            while (q.Count > 0)
            {
                string cur = q.Dequeue();
                int d = visited[cur];
                foreach (var r in map.Roads)
                {
                    string next = r.a == cur ? r.b : r.b == cur ? r.a : null;
                    if (next == null || visited.ContainsKey(next)) continue;
                    if (next == res.parentNode) return d + 1;
                    visited[next] = d + 1;
                    q.Enqueue(next);
                }
            }
            return 99;
        }

        internal bool CanRaidResource(RegionalResourceNode res, out int hops)
        {
            hops = ResourceHopDistance(res);
            return hops <= 1;
        }

        internal int ResourceNodesLostByFaction(string factionId) =>
            RegionalResources.Count(r => r.parentFaction == factionId && PlayerOwnsResource(r.id));

        /// <summary>Each outer resource node stripped away from an enemy sect reduces its effective strength by 12.</summary>
        internal int EffectiveFactionStrength(MapFaction faction)
        {
            if (faction == null) return 50;
            int raw = Diplomacy.Strength(faction);
            int lost = ResourceNodesLostByFaction(faction.id);
            return Mathf.Max(20, raw - lost * 12);
        }

        internal void ApplyRegionalResourceTurn(MonthlyReport report)
        {
            EconomyXun(report); // v1129 S2ECON: AI holders earn from their points too; 客卿 wages / hiring
            int silver = 0, food = 0, mat = 0, heal = 0;
            int ownedCount = 0;
            foreach (var res in RegionalResources)
            {
                if (!PlayerOwnsResource(res.id)) continue;
                ownedCount++;
                silver += res.silverPerXun;
                food += res.foodPerXun;
                mat += res.materialsPerXun;
                heal += res.healBonus;
            }
            if (ownedCount == 0) return;
            Silver += silver;
            Food += food;
            Story.materials += mat;
            if (heal > 0)
            {
                Protagonist.injury = Mathf.Max(0, Protagonist.injury - heal);
                foreach (var d in Disciples) d.injury = Mathf.Max(0, d.injury - heal);
            }
            var parts = new List<string>();
            if (silver > 0) parts.Add($"銀 +{silver}");
            if (food > 0) parts.Add($"糧 +{food}");
            if (mat > 0) parts.Add($"建材 +{mat}");
            if (heal > 0) parts.Add("溫泉／藥谷療傷");
            report?.Lines.Add($"附屬資源點（{ownedCount} 處）：{string.Join("・", parts)}");
        }

        // ── #11 Living Sandbox AI (AI constructs buildings, diplomacy & Jianghu encounters) ──

        private static readonly string[] AiBuildPool = { "field", "teahouse", "quarters", "workshop", "infirmary", "smith", "library" };

        internal void SandboxAiMonth(MonthlyReport report)
        {
            var ownedSet = new HashSet<string>(OwnedStrongholds());
            var factions = WorldMapData.Load().Factions.Where(f => f != null && !string.IsNullOrEmpty(f.seat) && !ownedSet.Contains(f.seat)).ToArray();
            if (factions.Length == 0) return;

            // 1. One AI faction constructs a real building in its stronghold each month
            var builder = factions[UnityEngine.Random.Range(0, factions.Length)];
            var rec = GetOrCreateStronghold(builder.seat, builder.id);
            int emptySlot = Array.FindIndex(rec.buildingIds, (id) => string.IsNullOrEmpty(id));
            if (emptySlot >= 0 && emptySlot < 9)
            {
                string pick = AiBuildPool[UnityEngine.Random.Range(0, AiBuildPool.Length)];
                rec.buildingIds[emptySlot] = pick;
                AiBuildingGrowth(builder.id, pick); // v1129 S: the building really strengthens the realm
                string bName = Data.Buildings.FirstOrDefault(b => b.id == pick)?.name ?? pick;
                report?.Lines.Add($"江湖動態：{builder.Label}於{WorldMapData.Load().NodeLabel(builder.seat)}擴建了【{bName}】，實力更進一層。");
            }

            // 2. Living inter-faction diplomacy / Jianghu encounter rumor
            if (factions.Length >= 2 && UnityEngine.Random.value < 0.65f)
            {
                var a = factions[UnityEngine.Random.Range(0, factions.Length)];
                var b = factions[UnityEngine.Random.Range(0, factions.Length)];
                if (a != b)
                {
                    int roll = UnityEngine.Random.Range(0, 3);
                    // v1129 S: the trade / rift rumours now change the living world (were text only).
                    if (roll == 0 && AiRumourTrade(a.id, b.id))
                        report?.Lines.Add($"江湖動態：{a.Label}與{b.Label}互派使者通商結好，聲勢漸隆。");
                    else if (roll == 1 && AiRumourArt(a.id))
                        report?.Lines.Add($"江湖動態：{a.Label}門下弟子於秘境偶得前朝劍譜，門中武風大盛。");
                    else if (roll == 2 && AiRumourRift(a.id, b.id))
                        report?.Lines.Add($"江湖動態：{a.Label}與{b.Label}因外圍資源歸屬生隙，雙方關係趨緊。");
                }
            }
        }
    }
}
