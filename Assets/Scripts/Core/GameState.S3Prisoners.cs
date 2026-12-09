using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    [Serializable]
    public sealed class GatePrisoner
    {
        public string faction, name, portrait, gender, rank, personality;
        public string disposition;
        public bool held;
        public int age, joinedMonth, strainedMonth, appealedXun;
        internal string DiscipleId => "gate_" + faction + "_" + name;
        internal bool Available => disposition == "captured";
    }

    public sealed partial class StoryProgress
    {
        public GatePrisoner[] gatePrisoners;
    }

    internal enum PrisonerOrder { Persuade, Hold, Release, Execute }

    public sealed partial class GameState
    {
        internal const int PrisonerGift = 30;
        internal GatePrisoner[] GatePrisoners => Story.gatePrisoners ?? Array.Empty<GatePrisoner>();

        internal static double GateDeathChance(GateMorale kind, int role) => kind switch
        {
            GateMorale.Renowned => role == 2 ? .02 : .04,
            GateMorale.Bandit => .12,
            _ => .07
        };

        private static StoryCharacter[] gateCharacters;
        internal static StoryCharacter GateCharacter(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            string shortName = name.Split('　').Last().Trim();
            gateCharacters ??= M2Data.Load<CharacterCatalog>("characters").storyCharacters ?? Array.Empty<StoryCharacter>();
            return gateCharacters.FirstOrDefault(person => person != null && person.name == shortName);
        }

        internal bool GatePersonAvailable(string faction, string name) =>
            !GatePrisoners.Any(p => p.faction == faction && p.name == name && p.disposition != "released");

        internal GatePrisoner GateIdentity(MapFaction faction, string name, string portrait, string gender, string rank)
        {
            if (!GatePersonAvailable(faction.id, name)) return null;
            var character = GateCharacter(name);
            string disposition = character?.personality ?? "";
            string personality;
            if (disposition.Contains("剛烈") || disposition.Contains("剛直") || disposition.Contains("固執")) personality = "剛烈";
            else if (disposition.Contains("務實") || disposition.Contains("圓滑") || disposition.Contains("精明")) personality = "審勢";
            else personality = GateMoraleFor(faction) switch
            {
                GateMorale.Renowned => "剛烈",
                GateMorale.Merchant => "審勢",
                _ => "沉著"
            };
            return new GatePrisoner
            {
                faction = faction.id, name = name, portrait = portrait, gender = character?.gender ?? gender ?? "男",
                age = (character?.age ?? 0) > 0 ? character.age : 36, rank = rank ?? "B", personality = personality
            };
        }

        internal string TakeGatePrisoners(IEnumerable<GatePrisoner> outcomes)
        {
            var lines = new List<string>();
            foreach (var captive in outcomes)
            {
                if (GatePrisoners.Any(p => p.DiscipleId == captive.DiscipleId && p.disposition != "released")) continue;
                Story.gatePrisoners = GatePrisoners.Where(p => p.DiscipleId != captive.DiscipleId).Append(captive).ToArray();
                lines.Add(captive.Available
                    ? $"弟子引{captive.name}至階前：「此人傷重，已卸下兵刃，等掌門發落。」"
                    : $"弟子俯身探過鼻息：「{captive.name}血染石階，已是回天乏術。」");
            }
            foreach (var factionId in outcomes.Select(o => o.faction).Where(id => !string.IsNullOrEmpty(id)).Distinct())
                if (EnsureFactionSuccession(factionId) is string successionNews)
                    lines.Add(successionNews);
            return string.Join("\n", lines);
        }

        internal static float LoyaltyFactor(int loyalty) => loyalty < 40 ? Mathf.Lerp(.50f, .60f, loyalty / 39f)
            : loyalty < 70 ? Mathf.Lerp(.70f, .90f, (loyalty - 40) / 29f) : 1f;

        internal float LoyaltyFactor(string id) => Disciples.Find(d => d.id == id) is DiscipleData member
            ? LoyaltyFactor(member.loyalty) : 1f;

        internal void StrainRecruit(string id)
        {
            var captive = GatePrisoners.FirstOrDefault(p => p.disposition == "joined" && p.DiscipleId == id);
            if (captive != null) captive.strainedMonth = MonthStamp;
        }

        internal bool CanRefuseBattle(DiscipleData member, float roll) => member.loyalty < 40 && roll < .12f
            && GatePrisoners.Any(p => p.disposition == "joined" && p.DiscipleId == member.id);

        internal void UpdatePrisonerLoyalty(MonthlyReport report, Func<float> roll)
        {
            foreach (var p in GatePrisoners.Where(p => p.disposition == "joined"))
            {
                var member = Disciples.Find(d => d.id == p.DiscipleId);
                if (member == null) continue;
                int months = Math.Max(0, MonthStamp - p.joinedMonth);
                member.loyalty = Math.Max(member.loyalty, Math.Min(55, 22 + 2 * months));
                if (member.loyalty >= 40 || p.strainedMonth != MonthStamp - 1 || IsDispatched(member.id)) continue;
                float chance = roll();
                if (chance >= .18f) continue;
                Disciples.Remove(member);
                if (Story.delegateId == member.id) Story.delegateId = null;
                bool returned = chance < .09f;
                p.disposition = returned ? "released" : "departed";
                report.Lines.Add(returned
                    ? $"{member.name}夜裏捲起行囊，循小道下山。山腳有人提燈相候，正是{member.origin}的舊識。"
                    : $"{member.name}趁夜離山，只留一封短箋：「門下已無可留之處，願掌門珍重。」");
            }
        }

        internal float PersuadePrisonerChance(GatePrisoner p, bool gift)
        {
            var faction = FindFaction(p.faction);
            var kind = faction == null ? GateMorale.Ordinary : GateMoraleFor(faction);
            float baseline = kind switch
            {
                GateMorale.Renowned => .07f,
                GateMorale.Bandit => .42f,
                GateMorale.Merchant => .50f,
                _ => .25f
            };
            float attitude = p.personality switch { "剛烈" => -.07f, "審勢" => .07f, _ => 0 };
            return Mathf.Clamp(baseline + .012f * (AssignmentSystem.Eloquence(this, HeroId) - 15)
                + attitude + (gift ? .12f : 0) - (p.held ? .08f : 0), .02f, kind == GateMorale.Renowned ? .20f : .90f);
        }

        internal (string line, DiscipleData recruit) ResolvePrisoner(GatePrisoner p, PrisonerOrder order, bool gift, float roll)
        {
            if (p == null || !GatePrisoners.Contains(p) || !p.Available) return ("弟子拱手：「此人早已有了去處。」", null);
            string name = p.name;
            switch (order)
            {
                case PrisonerOrder.Hold:
                    p.held = true;
                    return ($"弟子收起兵刃：「{name}且在石室養傷，去留容後再議。」", null);
                case PrisonerOrder.Release:
                    p.disposition = "released";
                    return ($"門人解開繩索。{name}回身一揖：「今日得活，他日江湖再見。」", null);
                case PrisonerOrder.Execute:
                    if (!p.held) return ("弟子低聲道：「人還未押入石室，請掌門先下令收押。」", null);
                    p.disposition = "dead";
                    ApplyEffects(new[] { new GameEffect { key = "relation", @ref = p.faction, value = -40 } });
                    GainReputation(8, ReputationKind.Evil);
                    if (FindFaction(p.faction) is MapFaction foe && GateMoraleFor(foe) == GateMorale.Renowned)
                        GainReputation(-12, ReputationKind.Good);
                    string execSuccession = EnsureFactionSuccession(p.faction);
                    return ($"次日，{name}伏誅的消息傳下山去。舊門弟子素衣縞冠，立誓要討回這筆血債。"
                        + (execSuccession != null ? "\n" + execSuccession : ""), null);
                default:
                    if (p.appealedXun == XunStamp) return ($"{name}轉過臉去：「今旬話已說盡，改日再來罷。」", null);
                    if (gift && Silver < PrisonerGift) return ("掌事低頭道：「庫中銀兩不足，這份盤纏一時拿不出來。」", null);
                    p.appealedXun = XunStamp;
                    if (gift) Apply(new Yield { silver = -PrisonerGift });
                    if (roll >= PersuadePrisonerChance(p, gift))
                        return ($"{name}垂眼望著手上舊繭：「山門雖破，舊誓猶在。此事恕難從命。」", null);
                    p.disposition = "joined";
                    p.joinedMonth = MonthStamp;
                    var recruit = new DiscipleData
                    {
                        id = p.DiscipleId, name = name, portrait = p.portrait, gender = p.gender,
                        age = p.age > 0 ? p.age : 36, rank = p.rank, cap = p.rank, personality = p.personality,
                        title = "入門弟子", loyalty = p.held ? 22 : 34, injury = 12,
                        origin = NameOf(p.faction)
                    };
                    CarryCaptiveMartial(p, recruit);
                    recruit = CloneDisciple(recruit);
                    EnsurePortrait(recruit);
                    Disciples.Add(recruit);
                    AssignmentSystem.StartAsNovice(this, recruit.id);
                    return ($"{name}收劍入鞘：「承掌門一席之地。我願留下，來日再論交心。」", recruit);
            }
        }
    }
}
