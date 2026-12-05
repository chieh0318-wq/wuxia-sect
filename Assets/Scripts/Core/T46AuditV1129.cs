#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public static class T46AuditV1129
    {
        private const string Hero = GameState.HeroId;

        public static void Run()
        {
            var data = GameData.Load();
            // v1129 T49: the new C 入門冊 are covered by T49AuditV1129; T46 keeps its two A+ production manuals.
            var production = MartialArts.All.Where(art => !art.Combat && art.source is "realm" or "manual" &&
                !T48ManualSources.IntroC.Contains(art.id)).ToArray();
            Check(production.Select(art => art.id).OrderBy(id => id)
                .SequenceEqual(new[] { "jiangshen_cuiren", "taiyi_huandan" }), "production manual catalogue");
            foreach (var art in production)
            {
                foreach (bool hero in new[] { true, false })
                foreach (bool hasLine in new[] { true, false })
                    Claim(data, art, hero, hasLine);
            }
            Refusals(data);
            OldSave(data, production);
            Debug.Log("T46 PASS");
        }

        private static void Claim(GameData data, MartialArt art, bool hero, bool hasLine)
        {
            var state = new GameState(data);
            var lines = hasLine ? new[] { new SkillLine { id = art.category, rank = "A", cap = "A" } }
                : new[] { new SkillLine { id = "sword", rank = "C", cap = "B" } };
            var member = new DiscipleData { id = "t46_reader", name = "領用者", lines = lines };
            if (hero) state.Protagonist.lines = lines;
            else state.Disciples.Add(member);
            string id = hero ? Hero : member.id;
            string label = $"{art.id} reader={id} hasLine={hasLine}";
            var realm = RealmContent.Data.treasures.Single(site => site.rewards?.Any(effect =>
                effect.key == "art" && effect.@ref == art.id) == true);
            state.ClaimTreasure(realm, attributeRoll: _ => 0);
            Check(Count(state, art.id) == 1, $"{label}: realm deposits one manual");
            string before = JsonUtility.ToJson(lines[0]);
            string result = state.AssignStoredManual(id, art.id);
            Check(result.StartsWith($"習得《{art.name}》") && Count(state, art.id) == 0 &&
                (hero ? state.KnowsArt(art.id) : state.ArtsOf(member).Contains(art)), $"{label}: learned and consumed");
            Check(state.MemberLines(id).SequenceEqual(lines), $"{label}: line list unchanged");
            Check(hasLine ? lines[0].rank == "A+" && lines[0].cap == "A+" && lines[0].capProgress == 180 &&
                    result.Contains("潛力 +180") :
                    JsonUtility.ToJson(lines[0]) == before && result == $"習得《{art.name}》",
                $"{label}: matching line bonus or exact no-line result");
            state.StoreRealmManual(art.id);
            Check(state.AssignStoredManual(id, art.id) == "此人已習得此藝，秘笈仍存庫房。" &&
                Count(state, art.id) == 1, $"{label}: duplicate leaves copy in inventory");
        }

        private static void Refusals(GameData data)
        {
            var state = new GameState(data);
            Check(state.AssignStoredManual(Hero, "taiyi_huandan") == "庫房沒有這份秘笈。", "missing stock");
            LegacySystem.AddInventory(state.Story, GameState.StoredManualPrefix + "expired_art", 1);
            Check(state.AssignStoredManual(Hero, "expired_art") == "找不到此秘笈對應的武藝，秘笈仍存庫房。" &&
                Count(state, "expired_art") == 1, "unresolved art leaves stock");
            state.StoreRealmManual("taiyi_huandan");
            Check(state.AssignStoredManual("missing_member", "taiyi_huandan") == "找不到指定的領用成員，秘笈仍存庫房。" &&
                Count(state, "taiyi_huandan") == 1, "unknown member leaves stock");
            state.Protagonist.lines = Array.Empty<SkillLine>();
            state.StoreRealmManual("pojun_zhanyue");
            Check(state.AssignStoredManual(Hero, "pojun_zhanyue") ==
                $"此人未習{EffectText.LineName("blade")}，秘笈仍存庫房。" &&
                !state.KnowsArt("pojun_zhanyue") && Count(state, "pojun_zhanyue") == 1, "combat line remains required");
            state.Protagonist.lines = new[] { new SkillLine { id = "alchemy", rank = "SS", cap = "SS" } };
            Check(state.AssignStoredManual(Hero, "taiyi_huandan") == "習得《太乙還丹術》" &&
                state.Protagonist.lines[0].cap == "SSS" && state.Protagonist.lines[0].capProgress == 0,
                "existing direct cap shift remains, zero applied cap XP is omitted");
        }

        private static void OldSave(GameData data, MartialArt[] production)
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Temp", $"t46-{Guid.NewGuid():N}.json");
            try
            {
                var previous = new GameState(data);
                foreach (var line in previous.Protagonist.lines) line.rank = line.cap = "A";
                foreach (var art in production)
                    previous.StoreRealmManual(art.id);
                Check(previous.Save(path), "write pre-fix inventory fixture");
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null, "load pre-fix inventory fixture");
                foreach (var art in production)
                    Check(Count(loaded, art.id) == 1 && !loaded.KnowsArt(art.id) &&
                        loaded.AssignStoredManual(Hero, art.id).StartsWith($"習得《{art.name}》"), $"old stock claim: {art.id}");
                Check(loaded.Save(path), "save claimed arts");
                var reloaded = GameState.LoadSave(data, path);
                Check(reloaded != null && production.All(art => reloaded.KnowsArt(art.id) && Count(reloaded, art.id) == 0),
                    "reloaded arts and consumed inventory");
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static int Count(GameState state, string id) =>
            LegacySystem.GetInventory(state.Story, GameState.StoredManualPrefix + id);

        private static void Check(bool result, string label)
        {
            if (!result) throw new InvalidOperationException("[T46] " + label);
            Debug.Log("[T46] OK " + label);
        }
    }
}
#endif
