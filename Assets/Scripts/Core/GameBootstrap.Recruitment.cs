using System;
using System.Linq;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Wuxia
{
    [Serializable] internal sealed class RecruitCatalog
    {
        public int baseApCost = 1, refreshSilver = 5, maxAcceptPerVisit = 1;
        public RecruitMethod[] methods;
        public string[] surnames, givenMale, givenFemale;
        public RecruitOrigin[] origins;
        public RecruitPersonality[] personalities;
        public Candidate[] specials;
    }

    [Serializable] internal sealed class RecruitMethod
    {
        public string id, name, desc;
        public int apCost = 1, silverCost, poolSize = 4, quality;
        public float rareChance = .05f, productionBias;
        public float[] rankWeights, capWeights;
    }

    [Serializable] internal sealed class RecruitOrigin { public string name; public string[] blurbs; }
    [Serializable] internal sealed class RecruitPersonality { public string id, name; public int loyalty; }
    [Serializable] internal sealed class RecruitStory
    {
        public string prompt, acceptText, rejectText, risk;
        public GameEffect[] acceptEffects;
    }
    [Serializable] public sealed class Aptitude { public int bone, insight; }
    [Serializable] internal sealed class Candidate : DiscipleData
    {
        public int silverCost;
        public RecruitStory story;
    }

    public sealed partial class GameBootstrap
    {
        private RecruitCatalog recruitment;
        private RecruitCatalog Recruitment => recruitment ??= NormalizeSpecials(M2Data.Load<RecruitCatalog>("recruit"));

        /// <summary>v1126d: specials name their personality by id ("devoted"); show and score it by its Chinese name.</summary>
        private static RecruitCatalog NormalizeSpecials(RecruitCatalog catalog)
        {
            foreach (var special in catalog?.specials ?? System.Array.Empty<Candidate>())
            {
                var match = catalog.personalities?.FirstOrDefault(entry => entry.id == special.personality || entry.name == special.personality);
                if (match == null) continue;
                special.personality = match.name;
                if (string.IsNullOrEmpty(special.trait) || special.trait == match.id) special.trait = match.name;
            }
            return catalog;
        }
        private TalentCatalog recruitTalents;
        private TalentCatalog RecruitTalents => recruitTalents ??= M2Data.Load<TalentCatalog>("talents");
        internal const string ElevationMethodId = "elevate_registered";
        private static readonly RecruitMethod ElevationMethod = new()
        {
            id = ElevationMethodId, name = "拔擢記名", desc = "從本門記名弟子中拔擢優秀者，升為外門弟子。"
        };

        private Candidate[] candidates;
        private SectUI.PickerSort recruitSort = new();
        private RecruitMethod activeMethod;
        private int accepted;
        private ActionData recruitmentAction;

        private void OpenRecruitment(ActionData action)
        {
            recruitmentAction = action;
            if (candidates != null)
            {
                ShowCandidates();
                return;
            }
            var methods = Recruitment.methods ?? new[]
            {
                new RecruitMethod { id = "public", name = "公開招徒", desc = "張貼告示，請附近鄉民來投帖。" },
                new RecruitMethod { id = "search", name = "江湖尋訪", desc = "派人沿商道尋訪有心習武之人。", silverCost = 8, quality = 1, rareChance = .2f },
                new RecruitMethod { id = "orphans", name = "收養孤兒", desc = "接納無依的孩子，給他們立身的機會。", poolSize = 3 }
            };
            if (!methods.Any(method => method.id == ElevationMethodId)) methods = methods.Append(ElevationMethod).ToArray();
            ui.ShowCreation("招收弟子", new[] { $"銀兩 {state.Silver}　行動力 {state.ActionPoints}／{state.ApMax}　（每回招賢限選 1 人；亦可私下重金挖角他派精英）" },
                new[] { ("返回", (Action)(() => ui.CloseModal(force: true))) }, null);
            foreach (var method in methods)
            {
                if (method.id == ElevationMethodId)
                {
                    ui.CreationChoice(method.name, method.desc, null, () => ShowElevation(method));
                    continue;
                }
                bool tutorialFunds = tutorial?.CanFund("recruit") == true;
                bool affordable = (state.ActionPoints >= method.apCost && state.Silver >= method.silverCost) || tutorialFunds;
                string reason = affordable ? "" : "　行動力或銀兩不足";
                ui.CreationChoice($"{method.name}　行動力 {method.apCost}／銀 {method.silverCost}{reason}",
                    method.desc, null, affordable ? () => Visit(method) : null);
            }
            var poachTargets = PoachableTargets();
            bool canOpenPoach = poachTargets.Length > 0;
            ui.CreationChoice(
                $"【私下挖角】拉攏他派門人　行動力 2／厚禮 45+ 銀{(canOpenPoach ? $"（可物色 {poachTargets.Length} 人）" : "（尚無已結識之他派精英）")}",
                "暗中遣使厚禮拜會他派精英門人，試圖勸其改投本門。成功率不高，成敗皆會損及兩派關係。",
                null, canOpenPoach ? (Action)OpenPoachRecruitment : null);
        }

        private void ShowElevation(RecruitMethod method, string result = null)
        {
            var eligible = AssignmentSystem.ElevationCandidates(state);
            var block = AssignmentSystem.ElevationCapacityBlock(state);
            var lines = new System.Collections.Generic.List<string> { method.desc };
            if (result != null) lines.Add(result);
            if (block != null) lines.Add($"目前無法拔擢：{block}。");
            if (eligible.Length == 0) lines.Add("目前沒有可拔擢的優秀記名弟子。");
            ui.ShowCreation(method.name, lines, new[] { ("返回招募", (Action)(() => OpenRecruitment(recruitmentAction))) }, null);
            foreach (var candidate in eligible)
            {
                var member = candidate.Member;
                ui.CreationChoice(member.name,
                    $"潛力上限 {RankSystem.At(candidate.Cap)}　當前品階 {RankSystem.At(candidate.Rank)}　根骨 {candidate.Constitution}　悟性 {candidate.Insight}",
                    null, block == null ? () => ConfirmElevation(method, member) : null);
            }
        }

        private void ConfirmElevation(RecruitMethod method, DiscipleData member)
        {
            ui.ShowCreation(method.name, new[] { $"拔擢{member.name}為外門弟子？" }, new[]
            {
                ("返回", (Action)(() => ShowElevation(method))),
                ("確認拔擢", (Action)(() => ResolveElevation(method, member.id)))
            }, null);
        }

        private void ResolveElevation(RecruitMethod method, string id)
        {
            string block = AssignmentSystem.TryElevate(state, id);
            ShowElevation(method, block ?? $"{state.Disciples.First(d => d.id == id).name}已升為外門弟子。");
        }

        private (StoryCharacter person, MapFaction faction, int giftSilver, int chancePct)[] PoachableTargets()
        {
            var factions = WorldMapData.Load().Factions;
            var list = new System.Collections.Generic.List<(StoryCharacter, MapFaction, int, int)>();
            foreach (var person in StoryCharacters)
            {
                if (person == null || string.IsNullOrEmpty(person.id) || !person.id.StartsWith("prodigy_", StringComparison.Ordinal))
                    continue;
                if (state.Disciples.Any(d => d.id == person.id)) continue;
                var faction = factions.FirstOrDefault(f => f.id == person.faction);
                if (faction == null || !state.IsFactionKnown(faction.id)) continue;
                int gift = RankSystem.Index(person.rank) >= RankSystem.Index("A") ? 60 : 45;
                int chance = PoachChancePct(person, faction);
                list.Add((person, faction, gift, chance));
            }
            return list.ToArray();
        }

        private int PoachChancePct(StoryCharacter target, MapFaction faction)
        {
            int cha = AssignmentSystem.Attribute(state, GameState.HeroId, "cha");
            int rel = state.RelationShift(faction.id);
            int affinity = state.CharacterRelation(target.id);
            float affinityBonus = Mathf.Clamp(affinity * 0.6f, 0f, 45f);
            float pct = 14f
                + (cha - 10) * 1.6f
                + Mathf.Min(12f, state.Reputation * 0.22f)
                + (rel >= 20 ? 6f : rel < -10 ? -6f : 0f)
                + affinityBonus;
            if (target.id is "prodigy_shaolin" or "prodigy_chicheng") pct -= 5f;
            return Mathf.Clamp(Mathf.RoundToInt(pct), 12, 75);
        }

        private string PoachBreakdownText(StoryCharacter target, MapFaction faction)
        {
            int cha = AssignmentSystem.Attribute(state, GameState.HeroId, "cha");
            int chaPct = Mathf.RoundToInt((cha - 10) * 1.6f);
            int repPct = Mathf.RoundToInt(Mathf.Min(12f, state.Reputation * 0.22f));
            int affinity = state.CharacterRelation(target.id);
            int affPct = Mathf.RoundToInt(Mathf.Clamp(affinity * 0.6f, 0f, 45f));
            return $"基礎 14%・魅力 {chaPct:+0;-0;0}%・聲望 +{repPct}%・私交({affinity}) +{affPct}%";
        }

        private void OpenPoachRecruitment()
        {
            var targets = PoachableTargets();
            ui.ShowCreation("私下挖角・他派門人",
                new[] { $"銀兩 {state.Silver}　行動力 {state.ActionPoints}／{state.ApMax}　新收記名弟子不限名額　｜　點選人物查看詳情與所屬門派情報；挖角須耗行動力 2 與厚禮。" },
                new[] { ("返回招賢", (Action)(() => OpenRecruitment(recruitmentAction))) }, null);
            if (targets.Length == 0)
            {
                ui.CreationChoice("暫無可挖角目標", "尚無已結識之他派精英門人。", null, null);
                return;
            }
            foreach (var (person, faction, gift, chance) in targets)
            {
                string block = state.ActionPoints < 2 ? "【行動力不足】" : state.Silver < gift ? "【銀兩不足】" : "";
                var capturedPerson = person;
                var capturedFaction = faction;
                int capturedGift = gift;
                int capturedChance = chance;
                ui.PoachChoiceCard(capturedPerson, capturedFaction, capturedGift, capturedChance, block,
                    () => OpenPoachDetail(capturedPerson, capturedFaction, capturedGift, capturedChance));
            }
        }

        private void OpenPoachDetail(StoryCharacter target, MapFaction faction, int giftSilver, int chancePct)
        {
            var missing = new System.Collections.Generic.List<string>();
            if (state.ActionPoints < 2) missing.Add("行動力");
            if (state.Silver < giftSilver) missing.Add("銀兩");
            bool canPoach = missing.Count == 0;
            string poachLabel = canPoach ? "遣使挖角" : $"遣使挖角（尚缺{string.Join("、", missing)}）";

            var leader = FactionLeader(faction);
            string leaderName = leader?.name ?? faction.leader ?? "不詳";
            string seatName = WorldMapData.Load().NodeLabel(faction.seat);
            int relShift = state.RelationShift(faction.id);
            int attitude = state.Attitude(faction);
            int strength = Diplomacy.Strength(faction);

            int chanceLive = PoachChancePct(target, faction);
            bool canBefriend = state.ActionPoints >= 1 && state.Silver >= 10;
            string befriendLabel = canBefriend ? "私下結交（行1・銀10）" : "私下結交（銀/行不足）";

            ui.ShowPoachDetail(state, target, faction, leaderName, seatName, strength, relShift, attitude,
                giftSilver, chanceLive, PoachBreakdownText(target, faction), poachLabel, canPoach,
                () => ConfirmPoach(target, faction, giftSilver, chanceLive),
                befriendLabel, canBefriend, () => BefriendPoachTarget(target, faction, giftSilver),
                () =>
                {
                    ui.CloseModal(force: true);
                    OpenWorldMap();
                    map.FocusFaction(faction);
                },
                OpenPoachRecruitment);
        }

        private void BefriendPoachTarget(StoryCharacter target, MapFaction faction, int giftSilver)
        {
            if (capturing) { ExecuteBefriend(target, faction, giftSilver, GameState.HeroId); return; }
            ui.ChooseAssignment(state, $"私下結交・{target.name}", "diplomacy", 1,
                party => ExecuteBefriend(target, faction, giftSilver, party[0]),
                () => OpenPoachDetail(target, faction, giftSilver, PoachChancePct(target, faction)));
        }

        private void ExecuteBefriend(StoryCharacter target, MapFaction faction, int giftSilver, string envoyId)
        {
            if (AssignmentSystem.Block(state, envoyId) != null || state.ActionPoints < 1 || state.Silver < 10) return;
            var before = ActionSnapshot();
            if (!state.TrySpendAp(1, "befriend")) return;
            state.Pay(new Cost { silver = 10 });
            AssignmentSystem.Commit(state, new[] { envoyId }, "diplomacy", recordWork: false);
            AssignmentSystem.Credit(state, envoyId, 1);
            state.RecordTalentActivity(envoyId, "diplomacy");
            state.PracticeWork(envoyId, "diplomacy");

            int cha = AssignmentSystem.Attribute(state, envoyId, "cha");
            var pred = AssignmentSystem.Predict(state, "diplomacy", envoyId);
            int baseGain = 14;
            int chaBonus = Mathf.Clamp((cha - 10) / 2, -2, 8);
            int qualBonus = Mathf.Clamp(Mathf.RoundToInt((pred.Quality - 1f) * 14f), 0, 10);
            int gain = Mathf.Clamp(baseGain + chaBonus + qualBonus, 12, 32);
            state.ApplyEffects(new[] { new GameEffect { key = "charRelation", @ref = target.id, value = gain } });
            int nowAff = state.CharacterRelation(target.id);
            int nowChance = PoachChancePct(target, faction);
            ui.Refresh(state);
            ShowActionResult("私下結交", before,
                $"{state.SparName(envoyId)}與{target.name}以茶會友，私交好感 +{gain}（基礎 {baseGain}・魅力 {chaBonus:+0;-0;0}・交際能力 +{qualBonus}），現為 {nowAff}，正式挖角成功率約 {nowChance}%。",
                () => OpenPoachDetail(target, faction, giftSilver, nowChance),
                speakerId: target.id,
                spokenLine: "今日一席話令人受益匪淺。江湖路遠，日後有空不妨再敘。");
        }

        private void ConfirmPoach(StoryCharacter target, MapFaction faction, int giftSilver, int chancePct)
        {
            if (capturing) { ExecutePoach(target, faction, giftSilver, chancePct, GameState.HeroId); return; }
            ui.ChooseAssignment(state, $"私下說項・{target.name}", "diplomacy", 1,
                party => ExecutePoach(target, faction, giftSilver, chancePct, party[0]),
                () => OpenPoachDetail(target, faction, giftSilver, chancePct));
        }

        private void ExecutePoach(StoryCharacter target, MapFaction faction, int giftSilver, int chancePct, string envoyId)
        {
            if (AssignmentSystem.Block(state, envoyId) != null) return;
            var cost = new Cost { silver = giftSilver };
            if (!state.CanPay(cost) || !state.TrySpendAp(2, "poach")) return;
            var before = ActionSnapshot();
            state.Pay(cost);
            AssignmentSystem.Commit(state, new[] { envoyId }, "diplomacy");
            AssignmentSystem.Credit(state, envoyId, 2);

            int envoyCha = AssignmentSystem.Attribute(state, envoyId, "cha");
            int finalChance = Mathf.Clamp(chancePct + Mathf.RoundToInt((envoyCha - 10) * 0.8f), 10, 50);
            bool success = Random.Range(0, 100) < finalChance;
            if (success)
            {
                var recruit = new DiscipleData
                {
                    id = target.id,
                    name = target.name,
                    gender = string.IsNullOrEmpty(target.gender) ? "男" : target.gender,
                    age = target.age > 0 ? target.age : 19,
                    title = "外門客卿",
                    origin = $"{faction.Label}舊徒",
                    portrait = target.portrait ?? target.id,
                    blurb = target.desc ?? target.personality ?? $"原為{faction.Label}門下精英，受掌門誠意打動而改投本門。",
                    personality = target.personality ?? "傲氣",
                    trait = target.title ?? "江湖新秀",
                    loyalty = 52,
                    rank = target.rank ?? "A",
                    cap = target.cap ?? "S",
                    attrs = target.attrs?.Length == AttributeSystem.Count ? (int[])target.attrs.Clone() : new[] { 12, 12, 12, 12, 12, 12, 10 },
                    aptitude = new Aptitude { bone = 8, insight = 8 },
                    lines = RankSystem.Seed(target.lines, target.rank ?? "A", target.cap ?? "S", "B"),
                    talents = target.id switch
                    {
                        "prodigy_emei" => new[] { "side_step", "wind_speed" },
                        "prodigy_shaolin" => new[] { "stone_body", "iron_shirt" },
                        "prodigy_cui" => new[] { "perfect_recall", "sure_promise" },
                        "prodigy_chicheng" => new[] { "needle_gap", "keen_eye" },
                        "prodigy_sute" => new[] { "trade_skill", "wind_speed" },
                        _ => new[] { "keen_eye" }
                    },
                    signatureSkills = target.signatureSkills ?? Array.Empty<string>(),
                    look = CharacterFactory.ForRecruit(string.IsNullOrEmpty(target.gender) ? "男" : target.gender, "入門弟子")
                };
                state.Disciples.Add(recruit);
                state.EnsureAllSkillLevels();
                AssignmentSystem.StartAsNovice(state, recruit.id);
                world.SpawnDisciple(recruit);
                state.ApplyEffects(new[] { new GameEffect { key = "relation", @ref = faction.id, value = -25 } });
                AudioManager.Play("recruit");
                ui.Refresh(state);
                ShowCommands();
                ShowActionResult("私下挖角", before,
                    $"說項成功！{target.name}辭別{faction.Label}、改投本門（入門忠誠 52／100）。{faction.Label}震怒，雙方關係 −25。",
                    speakerId: target.id,
                    spokenLine: $"既蒙掌門青眼相待，我願辭去{faction.Label}舊籍，改入貴派效力。只是日後舊門若來問罪，還望掌門護我周全。");
            }
            else
            {
                state.ApplyEffects(new[] { new GameEffect { key = "relation", @ref = faction.id, value = -15 } });
                ui.Refresh(state);
                ShowCommands();
                ShowActionResult("私下挖角", before,
                    $"說項失敗……{target.name}婉拒厚禮並將此事稟明師門。損失厚禮銀 {giftSilver}，{faction.Label}對本門關係 −15。",
                    speakerId: envoyId,
                    spokenLine: $"回稟掌門，{target.name}念及舊恩未肯動搖，反倒走漏了風聲，讓{faction.Label}察覺我們有意挖角。");
            }
        }

        private (string Label, float Chance, string Success, string Failure)[] RecruitOutcomes(RecruitMethod method)
        {
            bool hasSpecial = Recruitment.specials?.Any(special => !state.Disciples.Any(member => member.id == special.id)) == true;
            float rare = method.id != "public" && hasSpecial ? method.rareChance : 0;
            int count = Mathf.Clamp(method.poolSize + state.Story.recruitPoolSize, 3, 5);
            return new[]
            {
                ("特殊人選", rare, $"候選 {count} 人，含特殊人物 1 名", $"候選 {count} 人"),
                ("百工天分", method.productionBias, "隨機生活技能 +1 階", "沿用原階")
            };
        }

        private string recruiter = GameState.HeroId;

        private void Visit(RecruitMethod method)
        {
            if (capturing) { Visit(method, GameState.HeroId); return; }
            ui.ChooseAssignment(state, method.name, "recruit", 1,
                party => Visit(method, party[0]), () => OpenRecruitment(recruitmentAction),
                outcomes: _ => RecruitOutcomes(method));
        }

        private void Visit(RecruitMethod method, string worker)
        {
            if (AssignmentSystem.Block(state, worker) != null) return;
            var cost = new Cost { silver = Mathf.Max(0, method.silverCost) };
            tutorial?.Fund("recruit", cost);
            if (!state.CanPay(cost))
                return;
            if (!state.TrySpendAp(method.apCost, method.id) &&
                !(tutorial?.CanFund("recruit") == true && state.TrySpendAp(state.ActionPoints, method.id)))
                return;
            state.Pay(cost);
            recruiter = worker;
            AssignmentSystem.Commit(state, new[] { worker }, "recruit");
            AssignmentSystem.Credit(state, worker, 1);
            activeMethod = method;
            accepted = 0;
            FillCandidates();
        }

        private void FillCandidates()
        {
            recruitSort = new SectUI.PickerSort();
            int count = Mathf.Clamp(activeMethod.poolSize + state.Story.recruitPoolSize, 3, 5);
            candidates = Enumerable.Range(0, count).Select(_ => RollCandidate(activeMethod)).ToArray();
            if (Recruitment.specials?.Length > 0 && Random.value < activeMethod.rareChance)
            {
                var unseen = Recruitment.specials.Where(special => !state.Disciples.Any(disciple => disciple.id == special.id)).ToArray();
                if (unseen.Length > 0)
                {
                    var special = JsonUtility.FromJson<Candidate>(JsonUtility.ToJson(Pick(unseen)));
                    if (string.IsNullOrWhiteSpace(special.title)) special.title = GameState.AutoTitle(special);
                    special.lines = RankSystem.Seed(special.lines, special.rank, special.cap, "B");
                    special.attrs = AttributeSystem.Normalize(special.attrs);
                    var personality = Recruitment.personalities?.FirstOrDefault(entry => entry.name == special.personality);
                    special.loyalty = Mathf.Clamp(50 + (personality?.loyalty ?? 0) + state.Story.loyaltyBonus + state.Legitimacy + 2 * (AssignmentSystem.Eloquence(state, recruiter) - 15), 0, 100);
                    if (special.look == null || string.IsNullOrEmpty(special.look.hairStyle))
                        special.look = CharacterFactory.ForRecruit(special.gender, special.title ?? "入門弟子");
                    candidates[count - 1] = special;
                }
            }
            foreach (var candidate in candidates)
                state.EnsurePortrait(candidate);
            ui.Refresh(state);
            ShowCommands();
            ShowCandidates();
        }

        private Candidate RollCandidate(RecruitMethod method)
        {
            bool female = Random.value < .5f;
            string gender = female ? "女" : "男";
            var origin = Pick(Recruitment.origins);
            var personality = Pick(Recruitment.personalities);
            var rank = RollTier(method.rankWeights, "C");
            var cap = RollTier(method.capWeights, "B");
            var lines = RankSystem.Seed(null, rank, RankSystem.At(Math.Max(RankSystem.Index(rank), RankSystem.Index(cap))), "B");
            if (method.productionBias > Random.value)
            {
                var production = lines.Where(line => !RankSystem.IsCombat(line.id)).ToArray();
                RankSystem.Shift(Pick(production), 1, false);
            }
            float quality = AssignmentSystem.Predict(state, "recruit", recruiter).Quality;
            var pool = (RecruitTalents.talents ?? Array.Empty<CreationOption>())
                .Where(talent => talent.modifiers?.Length > 0 && talent.legendClass != "laterOnly")
                .Where(talent => talent.rarity == "common" || Random.value < method.rareChance * quality)
                .OrderBy(talent => -Mathf.Log(Mathf.Max(.00001f, Random.value)) / Math.Max(1, talent.weight))
                .ToArray();
            var chosen = new System.Collections.Generic.List<CreationOption>();
            int count = Random.Range(1, 4);
            foreach (var talent in pool)
            {
                if (TalentRules.Compatible(talent, chosen, hero: false)) chosen.Add(talent);
                if (chosen.Count == count) break;
            }
            var talents = chosen.Select(talent => talent.id).ToArray();
            int tier = RankSystem.Index(rank);
            var signature = MartialArts.All.Where(art => art.Combat && art.source == "creation" &&
                    RankSystem.Index(art.tier) <= tier + 1)
                .OrderBy(art => Random.value).Take(tier >= RankSystem.Index("B") ? 2 : 1)
                .Select(art => art.id).ToArray();
            string name = (Pick(Recruitment.surnames) ?? Pick(new[] { "杜", "何", "葛", "林", "沈" })) +
                (Pick(female ? Recruitment.givenFemale : Recruitment.givenMale) ?? Pick(new[] { "青", "春山", "雲生", "照雨", "小滿" }));
            var candidate = new Candidate
            {
                id = "recruit_" + Guid.NewGuid().ToString("N"),
                name = name,
                gender = gender, age = Random.Range(12, 31),
                origin = origin?.name ?? "山下鄉里", blurb = (Pick(origin?.blurbs) ?? "聞訊來到山門，願在宗門習藝。").Replace("{name}", name),
                personality = personality?.name ?? "沉著", trait = personality?.name ?? "沉著",
                loyalty = Mathf.Clamp(50 + (personality?.loyalty ?? 0) + state.Story.loyaltyBonus + state.Legitimacy + 2 * (AssignmentSystem.Eloquence(state, recruiter) - 15), 0, 100),
                attrs = RollRecruitAttributes(rank, lines, method.quality),
                aptitude = new Aptitude { bone = Random.Range(1, 11), insight = Random.Range(1, 11) },
                lines = lines, talents = talents, signatureSkills = signature, silverCost = Mathf.Max(0, state.Data.Start.recruitCost + method.quality)
            };
            candidate.title = GameState.AutoTitle(candidate);
            candidate.look = CharacterFactory.ForRecruit(gender, candidate.title);
            return candidate;
        }

        private static int[] RollRecruitAttributes(string rank, SkillLine[] lines, int methodQuality)
        {
            int targetSum = rank switch
            {
                "S" or "SS" or "SSS" => 88,
                "A+" => 85,
                "A" => 82,
                "B" => 77,
                "C" => 72,
                _ => 67
            } + Mathf.Clamp(methodQuality * 2, -2, 2) + Random.Range(-2, 3);

            var attrs = Enumerable.Repeat(9, AttributeSystem.Count).ToArray();
            var best = lines?.Where(l => l != null)
                .OrderByDescending(l => RankSystem.Index(l.rank))
                .ThenByDescending(l => RankSystem.Index(l.cap))
                .FirstOrDefault()?.id;

            // Choose primary + secondary standout attributes matching best skill line or a natural archetype.
            int primary = best switch
            {
                "sword" or "blade" or "polearm" or "forging" => 0, // 武力
                "qinggong" or "hidden" => 1,                      // 身法
                "fist" or "farming" => 2,                         // 根骨
                "neigong" or "music" => 3,                        // 內力
                "medicine" or "alchemy" or "construction" => 4,   // 悟性
                "commerce" or "teaching" => 5,                    // 魅力
                _ => Random.Range(0, AttributeSystem.Count)
            };
            if (Random.value < 0.25f) primary = 6; // 幸運福星型弟子
            int secondary = Random.Range(0, AttributeSystem.Count);
            if (secondary == primary) secondary = (primary + Random.Range(1, AttributeSystem.Count)) % AttributeSystem.Count;

            attrs[primary] += Random.Range(4, 6);
            attrs[secondary] += Random.Range(2, 4);
            // Dip 1-2 off-stats so the character feels specialized rather than flat.
            for (int d = 0; d < 2; d++)
            {
                int weak = Random.Range(0, AttributeSystem.Count);
                if (weak != primary && weak != secondary && attrs[weak] > 7)
                    attrs[weak] -= Random.Range(1, 3);
            }

            int guard = 0;
            while (attrs.Sum() < targetSum && guard++ < 100)
            {
                int idx = Random.value < 0.45f ? (Random.value < 0.6f ? primary : secondary) : Random.Range(0, AttributeSystem.Count);
                if (attrs[idx] < 17) attrs[idx]++;
            }
            while (attrs.Sum() > targetSum && guard++ < 200)
            {
                int idx = Random.Range(0, AttributeSystem.Count);
                if (idx != primary && attrs[idx] > 6) attrs[idx]--;
                else if (attrs[idx] > 7) attrs[idx]--;
            }
            return attrs;
        }

        private static T Pick<T>(T[] values) where T : class =>
            values?.Length > 0 ? values[Random.Range(0, values.Length)] : null;

        internal static string RollTier(float[] weights, string fallback)
        {
            if (weights?.Length != 7 || weights.Sum() <= 0)
                return fallback;
            float roll = Random.value * weights.Sum();
            for (int tier = 0; tier < weights.Length; tier++)
                if ((roll -= weights[tier]) <= 0)
                    return RankSystem.At(tier);
            return fallback;
        }

        private int RecruitPrice(Candidate candidate) => Mathf.Max(0,
            Mathf.RoundToInt(candidate.silverCost * (1 + state.Story.recruitCostPct / 100f)));

        private const string Recruited = "已收入門下";

        private string RecruitRestriction(Candidate candidate)
        {
            if (state.Disciples.Contains(candidate))
                return Recruited;
            if (accepted >= Recruitment.maxAcceptPerVisit)
                return "這一趟收徒名額已滿";
            if (!state.CanPay(recruitmentAction.cost, RecruitPrice(candidate)) && tutorial?.CanFund("recruit") != true)
                return "銀兩或糧食不足";
            return "";
        }

        private void ShowCandidates()
        {
            var buttons = new System.Collections.Generic.List<(string, Action)>
            {
                ("返回", () => ui.CloseModal(force: true)),
                ("謝絕餘下人選", () => { candidates = null; ShowCommands(); ui.CloseModal(force: true); })
            };
            if (accepted < Recruitment.maxAcceptPerVisit && state.Silver >= Recruitment.refreshSilver)
                buttons.Add(($"再尋訪　銀 {Recruitment.refreshSilver}", () =>
                {
                    state.Pay(new Cost { silver = Recruitment.refreshSilver });
                    FillCandidates();
                }));
            ui.ShowCreation(activeMethod.name,
                new[] { $"銀兩 {state.Silver}　已收徒 {accepted}／{Recruitment.maxAcceptPerVisit}　新收記名弟子不限床位。", $"外門以上床位 {AssignmentSystem.RankedCount(state)}／{state.Beds}　點姓名可查候選人詳情。" }, buttons, null);
            ui.RecruitPicker(candidates, recruitSort, RecruitPrice, RecruitRestriction, ShowCandidates, ReviewCandidate);
        }

        private void ReviewCandidate(Candidate candidate)
        {
            string reason = RecruitRestriction(candidate);
            Action enlist = reason.Length == 0 ? () => AcceptCandidate(candidate) : null;
            ui.ShowCreation(candidate.name, new[] { candidate.story?.prompt ?? candidate.blurb, candidate.story?.acceptText },
                new[] { ("返回人選", (Action)ShowCandidates) }, null);
            ui.RecruitCard(candidate, RecruitTalents.talents ?? Array.Empty<CreationOption>(),
                RecruitPrice(candidate), reason, enlist);
        }

        private void AcceptCandidate(Candidate candidate)
        {
            if (RecruitRestriction(candidate).Length > 0 || !candidates.Contains(candidate))
                return;
            var before = ActionSnapshot();
            Cost cost = recruitmentAction.cost;
            int silver = RecruitPrice(candidate);
            tutorial?.Fund("recruit", cost, silver);
            if (!state.CanPay(cost, silver))
                return;
            state.Pay(cost, silver);
            state.Apply(recruitmentAction.effect);
            if (string.IsNullOrWhiteSpace(candidate.title) || candidate.title is "入門弟子" or "記名弟子")
                candidate.title = GameState.AutoTitle(candidate);
            candidate.trait ??= candidate.personality;
            state.Disciples.Add(candidate);
            state.EnsureAllSkillLevels();
            AssignmentSystem.StartAsNovice(state, candidate.id);
            world.SpawnDisciple(candidate);
            AudioManager.Play("recruit");
            if (candidate.story != null)
            {
                state.ApplyEffects(candidate.story.acceptEffects);
                if (!string.IsNullOrEmpty(candidate.story.risk))
                    state.ApplyEffects(new[] { new GameEffect { key = "flag", @ref = candidate.story.risk, value = 1 } });
            }
            accepted++;
            tutorial?.Record("recruit");
            bool doneVisit = accepted >= Recruitment.maxAcceptPerVisit;
            if (doneVisit) candidates = null;
            ui.Refresh(state);
            ShowCommands();
            ShowActionResult("招收弟子", before, $"{candidate.name}以記名弟子身分入門，入門忠誠 {candidate.loyalty}／100。",
                doneVisit ? (Action)null : ShowCandidates,
                speakerId: candidate.id,
                spokenLine: candidate.story?.acceptText ?? $"弟子{candidate.name}拜見掌門！往後必勤勉修習，不負山門栽培。");
        }

        private void CaptureRecruitment()
        {
            recruitmentAction = data.Actions.First(action => action.type == "recruit");
            activeMethod = Recruitment.methods?.FirstOrDefault() ?? new RecruitMethod { id = "public", name = "公開招徒" };
            accepted = 0;
            FillCandidates();
        }
    }
}
