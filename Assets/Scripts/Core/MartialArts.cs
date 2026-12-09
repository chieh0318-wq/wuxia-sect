using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>One entry of martial_arts.json (v1124 C14). Creation arts share their id with skills.json.</summary>
    [Serializable] internal sealed class MartialArt
    {
        public string id, name, category, tier, source, how, slot, desc, move;
        public string[] holders, techniques;
        public string attribute;
        public int attributeBonus;
        internal bool Combat => RankSystem.IsCombat(category);
    }

    [Serializable] internal sealed class MartialArtCatalog { public string note; public MartialArt[] arts; }

    /// <summary>
    /// v1124 C14: every martial art in the game — the creation picks plus the far larger set only reachable through
    /// 師承、秘笈、奇遇、秘境 and faction masters. Also picks the battle moves a character fights with.
    /// </summary>
    internal static class MartialArts
    {
        private static MartialArt[] all;
        internal static MartialArt[] All => all ??= (M2Data.Load<MartialArtCatalog>("martial_arts").arts ?? Array.Empty<MartialArt>())
            .Where(art => art != null && !string.IsNullOrEmpty(art.id)).ToArray();

        internal static MartialArt Find(string idOrName) => string.IsNullOrEmpty(idOrName) ? null :
            All.FirstOrDefault(art => art.id == idOrName) ?? All.FirstOrDefault(art => art.name == idOrName);

        internal static string[] KnownMoves(IEnumerable<MartialArt> arts, string preferredLine, Func<string, bool> exists) =>
            arts.Where(art => art.Combat)
                .OrderByDescending(art => art.category == preferredLine)
                .ThenByDescending(art => RankSystem.Order(art.tier))
                .SelectMany(art => new[] { art.move }.Concat(art.techniques ?? Array.Empty<string>()))
                .Where(id => !string.IsNullOrEmpty(id) && exists(id)).Distinct().ToArray();

        /// <summary>
        /// Battle slot overrides ("skill" / "ultimate" → battle_skills.json id) for a set of known arts: the
        /// highest-tier art on the preferred line wins each slot, then the highest-tier art on any combat line.
        /// </summary>
        internal static Dictionary<string, string> Moves(IEnumerable<MartialArt> known, string preferredLine,
            Func<string, bool> exists)
        {
            var moves = new Dictionary<string, string>();
            var usable = (known ?? Array.Empty<MartialArt>()).Where(art => art != null && art.Combat &&
                !string.IsNullOrEmpty(art.move) && exists(art.move)).ToArray();
            foreach (string slot in new[] { "skill", "ultimate" })
            {
                var pick = usable.Where(art => (art.slot ?? "skill") == slot)
                    .OrderByDescending(art => art.category == preferredLine)
                    .ThenByDescending(art => RankSystem.Order(art.tier)).FirstOrDefault();
                if (pick != null) moves[slot] = pick.move;
            }
            return moves;
        }
    }

    public sealed partial class GameState
    {
        /// <summary>Arts the protagonist knows: creation picks plus everything learned in play.</summary>
        internal IEnumerable<MartialArt> ProtagonistArts =>
            (Protagonist.skills ?? Array.Empty<string>()).Concat(Protagonist.arts ?? Array.Empty<string>())
            .Distinct().Select(MartialArts.Find).Where(art => art != null);

        /// <summary>A disciple's arts; authored disciples always use the current data (old saves keep stale lists).</summary>
        internal IEnumerable<MartialArt> ArtsOf(DiscipleData member) =>
            (Data.Disciples.FirstOrDefault(seed => seed.id == member?.id)?.signatureSkills ?? member?.signatureSkills
                ?? Array.Empty<string>()).Concat(member?.learnedArts ?? Array.Empty<string>())
                .Select(MartialArts.Find).Where(art => art != null).Distinct();

        internal string LearnDiscipleArt(DiscipleData member, string id, bool sectInstruction)
        {
            var art = MartialArts.Find(id);
            if (art == null || member == null) return "";
            if (sectInstruction && IsGuestOfficer(member.id)) return "客將不可由本門傳授崤山武學。";
            var line = Array.Find(member.lines, entry => entry.id == art.category);
            if (ArtsOf(member).Contains(art))
            {
                TrainLine(line, 1.5f);
                return $"{member.name}重讀《{art.name}》，修習進度 +1.5";
            }
            member.learnedArts = (member.learnedArts ?? Array.Empty<string>()).Append(art.id).ToArray();
            // v1168: a manual teaches the art only — no cap +1／rank +1 (the claim XP is added by the caller).
            if (!RankSystem.IsCombat(art.category)) FlushLifeBank(member.id, art.category);
            return $"{member.name}習得《{art.name}》";
        }

        internal bool KnowsArt(string id) => ProtagonistArts.Any(art => art.id == id);

        /// <summary>Adds an art taught by a breakthrough (the breakthrough already moved the cap): 「，習得《…》」.</summary>
        internal string RecordArt(string id, string worker = HeroId)
        {
            var art = MartialArts.Find(id);
            if (art == null || IsMinorPowerArt(art.id)) return ""; // v1168: 諸勢力 arts are never taught to 本門
            return RecordRewardArt(art, worker) ? $"，習得《{art.name}》" : "";
        }

        private bool RecordRewardArt(MartialArt art, string worker)
        {
            if (art == null) return false;
            if (worker == HeroId)
            {
                if (KnowsArt(art.id)) return false;
                Protagonist.arts = (Protagonist.arts ?? Array.Empty<string>()).Append(art.id).ToArray();
                EnsureAllSkillLevels();
                return true;
            }
            var member = Disciples.Find(d => d.id == worker);
            if (member == null || ArtsOf(member).Contains(art)) return false;
            member.learnedArts = (member.learnedArts ?? Array.Empty<string>()).Append(art.id).ToArray();
            EnsureAllSkillLevels();
            return true;
        }

        /// <summary>
        /// v1124 C14/C13: learns an art in play (奇遇、任務獎勵等直接習得).
        /// v1168 (裕傑 12/10): a manual gives XP only — the line's cap／rank are never shifted directly any more; the
        /// line gains the same on-claim 潛力 XP as a warehouse claim of that tier (<see cref="ManualClaimXp"/> 80／120／180).
        /// 諸勢力 arts (<see cref="IsMinorPowerArt"/>) are never taught to 本門.
        /// Returns a result line, or "" when the art is unknown, already learned or a 諸勢力 art.
        /// </summary>
        internal string LearnArt(string id, string worker = HeroId)
        {
            var art = MartialArts.Find(id);
            if (art == null || IsMinorPowerArt(art.id) || !RecordRewardArt(art, worker)) return "";
            var line = RewardLine(art.category, worker);
            if (line == null) return $"習得《{art.name}》";
            string xp = ApplyManualClaimXp(worker, line, art);
            return $"習得《{art.name}》：{EffectText.LineName(art.category)} {line.rank}／{line.cap}{xp}";
        }
    }
}
