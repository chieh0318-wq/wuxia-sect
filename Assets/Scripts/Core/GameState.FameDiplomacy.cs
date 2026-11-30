using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using UnityEngine;

namespace Wuxia
{
    [Serializable]
    internal sealed class FactionFame
    {
        public int good, evil, neutral;
        internal int Total => good + evil + neutral;
        internal bool Orthodox => good >= 30 && good > evil * 2;

        private static Dictionary<string, FactionFame> profiles;

        internal static FactionFame Of(MapFaction faction)
        {
            profiles ??= Load();
            return profiles.TryGetValue(faction.id, out var fame)
                ? fame : new FactionFame { neutral = faction.reputation };
        }

        private static Dictionary<string, FactionFame> Load()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Data", "faction_fame.json");
            try
            {
                using var file = File.OpenRead(path);
                var json = new DataContractJsonSerializer(typeof(Dictionary<string, FactionFame>),
                    new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
                return (Dictionary<string, FactionFame>)json.ReadObject(file);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[FactionFame] {error.Message}");
                return new Dictionary<string, FactionFame>();
            }
        }
    }

    public sealed partial class GameState
    {
        internal float FameGap(MapFaction faction) =>
            Mathf.Clamp((Reputation - FactionFameTotal(faction)) * .006f, -.45f, .45f);

        internal float FameAffinity(DiploAction action, MapFaction faction)
        {
            int goodwill = Mathf.Max(0, GoodFame - EvilFame);
            if (FactionFame.Of(faction).Orthodox && action.id is "trade" or "pact" or "alliance")
                return Mathf.Min(.2f, goodwill * .004f);
            if (action.id == "intimidate" || ((faction.Outlaw || Diplomacy.Group(faction) == "merchant"
                || faction.id == "nongchao") && action.id is "vassal" or "merge" or "trade"))
                return Mathf.Min(.18f, EvilFame * .004f);
            return 0;
        }

        internal int LeagueFamePriority(MapFaction faction) =>
            FactionFame.Of(faction).Orthodox ? Mathf.Min(20, EvilFame / 3) : 0;
    }
}
